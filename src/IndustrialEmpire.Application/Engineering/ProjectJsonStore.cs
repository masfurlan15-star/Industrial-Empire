using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Application.Engineering;

public enum DetectedSaveArtifactKind
{
    LegacyM0SimulationSnapshot = 0,
    M2HydraulicExecutionSnapshot = 1,
    M3EditableEngineeringProject = 2,
    M4EditableAutomationProject = 3,
    M4AutomationExecutionSnapshot = 4
}

public sealed record UnifiedCompatibleEnvelope(
    DetectedSaveArtifactKind Kind,
    string DetectedSchemaVersion,
    SimulationSnapshot? LegacyM0Snapshot = null,
    HydraulicEngineSnapshot? M2HydraulicSnapshot = null,
    IndustrialProject? M3Project = null,
    AutomationEngineSnapshot? M4AutomationSnapshot = null);

/// <summary>
/// Versioned JSON persistence for editable M3/M4 IndustrialProjects (*.ieproj.json, schema 0.4.0-m3-project / 0.5.0-m4-project)
/// and M4 co-simulation execution snapshots (*.ieauto.json, schema 0.5.0-m4-automation-snapshot).
/// Strictly separates editable engineering projects from runtime execution snapshots with atomic writes & .bak rotation.
/// Verifies backward compatibility across M0, M2, M3, and M4 schemas.
/// </summary>
public sealed class ProjectJsonStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FormatIdentifier => "json-m4-project";

    private sealed record FbdBlockDto(
        string BlockId,
        FbdBlockKind Kind,
        string Label,
        string Comment,
        Vec2D Position2D,
        FbdBlockParameters Parameters);

    private sealed record FbdProgramDto(
        string ProgramId,
        string Name,
        string Description,
        string SchemaVersion,
        int ProgramVersion,
        string? BoundControllerId,
        string? TemplateOriginId,
        int NextCounter,
        List<FbdBlockDto> Blocks,
        List<FbdWire> Wires);

    private sealed record ProjectFileDto(
        string SchemaVersion,
        string ProjectId,
        string Name,
        string Description,
        double SiteWidthMeters,
        double SiteDepthMeters,
        ProjectViewSettings ViewSettings,
        int NextEntityCounter,
        List<FacilityUnit> Facilities,
        List<ProjectEquipmentDto> Equipments,
        List<ProjectConnectionDto> Connections,
        List<FbdProgramDto>? Programs = null,
        List<ControllerProjectConfig>? ControllerConfigs = null);

    private sealed record ProjectEquipmentDto(
        string Id,
        string CatalogId,
        string FacilityId,
        string DisplayName,
        SpatialTransform Transform,
        EquipmentParameterOverrides Parameters,
        Vec2D? FlowsheetPosition2D);

    private sealed record ProjectConnectionDto(
        string ConnectionId,
        string FromEquipmentId,
        string FromPortId,
        string ToEquipmentId,
        string ToPortId,
        PortNetworkType NetworkType,
        string PipeCatalogId,
        int NominalDiameterMm,
        double InnerDiameterM,
        double RoughnessM,
        List<Vec3D> RouteWaypoints,
        double CalculatedLengthM,
        int ElbowCount,
        int ReducerCount,
        double CalculatedMinorLossK,
        bool IsManualRoute,
        double PipeRackElevationOffsetM);

    public void SaveProject(string targetPath, IndustrialProject project)
    {
        if (string.IsNullOrWhiteSpace(targetPath))
            throw new ArgumentException("Target path cannot be empty.", nameof(targetPath));
        ArgumentNullException.ThrowIfNull(project);

        bool hasAutomation = project.Programs.Count > 0 || project.ControllerConfigs.Count > 0;
        string schema = hasAutomation ? IndustrialProject.M4SchemaVersion : project.SchemaVersion;

        List<FbdProgramDto> progDtos = project.Programs.Select(p => new FbdProgramDto(
            p.ProgramId, p.Name, p.Description, p.SchemaVersion, p.ProgramVersion,
            p.BoundControllerId, p.TemplateOriginId, p.NextCounter,
            p.Blocks.Select(b => new FbdBlockDto(b.BlockId, b.Kind, b.Label, b.Comment, b.Position2D, b.Parameters)).ToList(),
            p.Wires.Select(w => w with { }).ToList())).ToList();

        ProjectFileDto dto = new(
            schema,
            project.ProjectId.Value,
            project.Name,
            project.Description,
            project.SiteWidthMeters,
            project.SiteDepthMeters,
            project.ViewSettings,
            project.NextEntityCounter,
            project.Facilities.ToList(),
            project.Equipments.Select(e => new ProjectEquipmentDto(
                e.Id.Value, e.CatalogId, e.FacilityId, e.DisplayName,
                e.Transform, e.Parameters, e.FlowsheetPosition2D)).ToList(),
            project.Connections.Select(c => new ProjectConnectionDto(
                c.ConnectionId, c.FromEquipmentId.Value, c.FromPortId, c.ToEquipmentId.Value, c.ToPortId,
                c.NetworkType, c.PipeCatalogId, c.NominalDiameterMm, c.InnerDiameterM, c.RoughnessM,
                new List<Vec3D>(c.RouteWaypoints), c.CalculatedLengthM, c.ElbowCount, c.ReducerCount,
                c.CalculatedMinorLossK, c.IsManualRoute, c.PipeRackElevationOffsetM)).ToList(),
            progDtos.Count > 0 ? progDtos : null,
            project.ControllerConfigs.Count > 0 ? project.ControllerConfigs.Values.ToList() : null);

        WriteAtomicJson(targetPath, dto);
    }

    public IndustrialProject LoadProject(string sourcePath, IndustrialCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            throw new ArgumentException("Source path cannot be empty.", nameof(sourcePath));
        ArgumentNullException.ThrowIfNull(catalog);

        string json = File.ReadAllText(sourcePath, Encoding.UTF8);
        return DeserializeProject(json, catalog, sourcePath);
    }

    public IndustrialProject DeserializeProject(string json, IndustrialCatalog catalog, string sourceLabel = "memory")
    {
        ProjectFileDto? dto = JsonSerializer.Deserialize<ProjectFileDto>(json, JsonOptions);
        if (dto is null || string.IsNullOrWhiteSpace(dto.SchemaVersion))
        {
            throw new InvalidDataException($"Project file '{sourceLabel}' is invalid or missing schemaVersion.");
        }

        if (!string.Equals(dto.SchemaVersion, IndustrialProject.CurrentSchemaVersion, StringComparison.Ordinal)
            && !string.Equals(dto.SchemaVersion, IndustrialProject.M4SchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Unsupported project schemaVersion '{dto.SchemaVersion}'; expected '{IndustrialProject.CurrentSchemaVersion}' or '{IndustrialProject.M4SchemaVersion}'.");
        }

        IndustrialProject proj = new(
            new StableId(dto.ProjectId),
            dto.Name,
            dto.Description ?? "",
            dto.SiteWidthMeters,
            dto.SiteDepthMeters,
            dto.ViewSettings,
            dto.SchemaVersion);

        TransactionalProjectEditor loader = new(proj, catalog);

        List<FacilityUnit> facs = dto.Facilities ?? [];
        if (facs.Count == 0)
        {
            loader.Execute(new AddFacilityCommand("Unidade Principal 01", Vec3D.Zero));
        }
        else
        {
            foreach (FacilityUnit f in facs) proj.RestoreFacilityOnLoad(f);
        }

        foreach (ProjectEquipmentDto eqDto in dto.Equipments ?? [])
        {
            if (!catalog.TryGetItem(eqDto.CatalogId, out _))
            {
                throw new InvalidDataException($"Project '{sourceLabel}' references unknown catalog item '{eqDto.CatalogId}'.");
            }

            proj.RestoreEquipmentOnLoad(new ProjectEquipment(
                new StableId(eqDto.Id), eqDto.CatalogId, eqDto.FacilityId, eqDto.DisplayName,
                eqDto.Transform, eqDto.Parameters, eqDto.FlowsheetPosition2D));
        }

        foreach (ProjectConnectionDto cDto in dto.Connections ?? [])
        {
            if (!proj.TryGetEquipment(cDto.FromEquipmentId, out _) || !proj.TryGetEquipment(cDto.ToEquipmentId, out _))
            {
                throw new InvalidDataException($"Project '{sourceLabel}' connection '{cDto.ConnectionId}' references missing equipment.");
            }

            proj.RestoreConnectionOnLoad(new ProjectConnection(
                cDto.ConnectionId, new StableId(cDto.FromEquipmentId), cDto.FromPortId,
                new StableId(cDto.ToEquipmentId), cDto.ToPortId, cDto.NetworkType,
                cDto.PipeCatalogId, cDto.NominalDiameterMm, cDto.InnerDiameterM, cDto.RoughnessM,
                cDto.RouteWaypoints ?? [], cDto.CalculatedLengthM, cDto.ElbowCount, cDto.ReducerCount,
                cDto.CalculatedMinorLossK, cDto.IsManualRoute, cDto.PipeRackElevationOffsetM));
        }

        if (dto.Programs is not null)
        {
            foreach (FbdProgramDto pDto in dto.Programs)
            {
                FbdProgramDefinition p = new(
                    pDto.ProgramId, pDto.Name, pDto.Description ?? "",
                    pDto.BoundControllerId, pDto.TemplateOriginId, pDto.SchemaVersion ?? FbdProgramDefinition.CurrentSchemaVersion)
                {
                    ProgramVersion = pDto.ProgramVersion,
                    NextCounter = Math.Max(1, pDto.NextCounter)
                };
                foreach (FbdBlockDto b in pDto.Blocks ?? [])
                    p.Blocks.Add(new FbdBlockNode(b.BlockId, b.Kind, b.Label, b.Position2D, b.Parameters, b.Comment));
                foreach (FbdWire w in pDto.Wires ?? [])
                    p.Wires.Add(w with { });
                proj.AddOrReplaceProgram(p);
            }
        }

        if (dto.ControllerConfigs is not null)
        {
            foreach (ControllerProjectConfig cfg in dto.ControllerConfigs)
            {
                proj.SetControllerConfig(cfg);
            }
        }

        proj.SetNextEntityCounterForLoad(Math.Max(dto.NextEntityCounter, proj.Equipments.Count + proj.Connections.Count + 1));
        return proj;
    }

    public void SaveAutomationSnapshot(string targetPath, AutomationEngineSnapshot snapshot)
    {
        if (string.IsNullOrWhiteSpace(targetPath)) throw new ArgumentException("Target path required.", nameof(targetPath));
        ArgumentNullException.ThrowIfNull(snapshot);
        WriteAtomicJson(targetPath, snapshot);
    }

    public AutomationEngineSnapshot LoadAutomationSnapshot(string sourcePath)
    {
        if (string.IsNullOrWhiteSpace(sourcePath)) throw new ArgumentException("Source path required.", nameof(sourcePath));
        string json = File.ReadAllText(sourcePath, Encoding.UTF8);
        AutomationEngineSnapshot? snap = JsonSerializer.Deserialize<AutomationEngineSnapshot>(json, JsonOptions);
        if (snap is null || !string.Equals(snap.SchemaVersion, AutomationExecutionEngine.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"Invalid or incompatible M4 automation snapshot schema in '{sourcePath}'.");
        }
        return snap;
    }

    public void SaveFbdProgram(string targetPath, FbdProgramDefinition program)
    {
        FbdProgramDto dto = new(
            program.ProgramId, program.Name, program.Description, program.SchemaVersion, program.ProgramVersion,
            program.BoundControllerId, program.TemplateOriginId, program.NextCounter,
            program.Blocks.Select(b => new FbdBlockDto(b.BlockId, b.Kind, b.Label, b.Comment, b.Position2D, b.Parameters)).ToList(),
            program.Wires.Select(w => w with { }).ToList());
        WriteAtomicJson(targetPath, dto);
    }

    public FbdProgramDefinition LoadFbdProgram(string sourcePath)
    {
        string json = File.ReadAllText(sourcePath, Encoding.UTF8);
        FbdProgramDto? pDto = JsonSerializer.Deserialize<FbdProgramDto>(json, JsonOptions);
        if (pDto is null || string.IsNullOrWhiteSpace(pDto.ProgramId))
            throw new InvalidDataException($"Invalid FBD program file '{sourcePath}'.");
        FbdProgramDefinition p = new(
            pDto.ProgramId, pDto.Name, pDto.Description ?? "", pDto.BoundControllerId, pDto.TemplateOriginId, pDto.SchemaVersion ?? FbdProgramDefinition.CurrentSchemaVersion)
        {
            ProgramVersion = pDto.ProgramVersion,
            NextCounter = Math.Max(1, pDto.NextCounter)
        };
        foreach (FbdBlockDto b in pDto.Blocks ?? [])
            p.Blocks.Add(new FbdBlockNode(b.BlockId, b.Kind, b.Label, b.Position2D, b.Parameters, b.Comment));
        foreach (FbdWire w in pDto.Wires ?? [])
            p.Wires.Add(w with { });
        return p;
    }

    /// <summary>
    /// Unified compatibility loader handling M0 (0.1.0), M2 (0.2.0), M3 (0.4.0), M4 editable projects (0.5.0),
    /// and M4 execution snapshots (0.5.0-m4-automation-snapshot).
    /// </summary>
    public UnifiedCompatibleEnvelope LoadAnyCompatible(string sourcePath, IndustrialCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(sourcePath))
            throw new ArgumentException("Source path cannot be empty.", nameof(sourcePath));

        string json = File.ReadAllText(sourcePath, Encoding.UTF8);
        using JsonDocument doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("schemaVersion", out JsonElement schemaEl))
        {
            throw new InvalidDataException($"File '{sourcePath}' is missing 'schemaVersion'.");
        }

        string schema = schemaEl.GetString() ?? "";
        if (string.Equals(schema, IndustrialProject.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.M3EditableEngineeringProject, schema, M3Project: DeserializeProject(json, catalog, sourcePath));
        }
        if (string.Equals(schema, IndustrialProject.M4SchemaVersion, StringComparison.Ordinal))
        {
            return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.M4EditableAutomationProject, schema, M3Project: DeserializeProject(json, catalog, sourcePath));
        }
        if (string.Equals(schema, AutomationExecutionEngine.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.M4AutomationExecutionSnapshot, schema, M4AutomationSnapshot: LoadAutomationSnapshot(sourcePath));
        }

        HydraulicJsonStateStore legacyAndM2Store = new();
        CompatibleSnapshotEnvelope env = legacyAndM2Store.LoadAnyCompatible(sourcePath);
        if (env.IsLegacyM0Snapshot)
        {
            return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.LegacyM0SimulationSnapshot, env.DetectedSchemaVersion, LegacyM0Snapshot: env.LegacyM0Snapshot);
        }

        return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.M2HydraulicExecutionSnapshot, env.DetectedSchemaVersion, M2HydraulicSnapshot: env.HydraulicM2Snapshot);
    }

    private static void WriteAtomicJson<T>(string targetPath, T payload)
    {
        string fullPath = Path.GetFullPath(targetPath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        string tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        string backupPath = $"{fullPath}.bak";
        string json = JsonSerializer.Serialize(payload, JsonOptions);

        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        if (File.Exists(fullPath)) File.Replace(tempPath, fullPath, backupPath, ignoreMetadataErrors: true);
        else File.Move(tempPath, fullPath);
    }
}
