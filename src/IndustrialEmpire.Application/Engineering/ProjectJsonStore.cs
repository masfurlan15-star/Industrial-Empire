using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Application.Engineering;

public enum DetectedSaveArtifactKind
{
    LegacyM0SimulationSnapshot = 0,
    M2HydraulicExecutionSnapshot = 1,
    M3EditableEngineeringProject = 2
}

public sealed record UnifiedCompatibleEnvelope(
    DetectedSaveArtifactKind Kind,
    string DetectedSchemaVersion,
    SimulationSnapshot? LegacyM0Snapshot = null,
    HydraulicEngineSnapshot? M2HydraulicSnapshot = null,
    IndustrialProject? M3Project = null);

/// <summary>
/// Versioned JSON persistence for editable M3 IndustrialProjects (*.ieproj.json, schema 0.4.0-m3-project).
/// Explicitly separated from runtime physics execution snapshots (*.iesim.json, schema 0.2.0-m2-experimental).
/// Uses atomic temp-file writes with .bak rotation and verifies compatibility with M0/M2/M3 files.
/// </summary>
public sealed class ProjectJsonStore
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    public string FormatIdentifier => "json-m3-project";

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
        List<ProjectConnectionDto> Connections);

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

        ProjectFileDto dto = new(
            project.SchemaVersion,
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
                c.CalculatedMinorLossK, c.IsManualRoute, c.PipeRackElevationOffsetM)).ToList());

        string fullPath = Path.GetFullPath(targetPath);
        string? dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        string tempPath = $"{fullPath}.{Guid.NewGuid():N}.tmp";
        string backupPath = $"{fullPath}.bak";
        string json = JsonSerializer.Serialize(dto, JsonOptions);

        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        if (File.Exists(fullPath))
        {
            File.Replace(tempPath, fullPath, backupPath, ignoreMetadataErrors: true);
        }
        else
        {
            File.Move(tempPath, fullPath);
        }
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

        if (!string.Equals(dto.SchemaVersion, IndustrialProject.CurrentSchemaVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Unsupported project schemaVersion '{dto.SchemaVersion}'; expected '{IndustrialProject.CurrentSchemaVersion}'.");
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

        // Restore facilities directly via AddFacility if missing
        List<FacilityUnit> facs = dto.Facilities ?? [];
        if (facs.Count == 0)
        {
            loader.Execute(new AddFacilityCommand("Unidade Principal 01", Vec3D.Zero));
        }
        else
        {
            foreach (FacilityUnit f in facs)
            {
                // Keep exact saved FacilityId via direct internal reconstruction helper
                RestoreFacility(proj, f);
            }
        }

        foreach (ProjectEquipmentDto eqDto in dto.Equipments ?? [])
        {
            if (!catalog.TryGetItem(eqDto.CatalogId, out _))
            {
                throw new InvalidDataException($"Project '{sourceLabel}' references unknown catalog item '{eqDto.CatalogId}'.");
            }

            ProjectEquipment eq = new(
                new StableId(eqDto.Id),
                eqDto.CatalogId,
                eqDto.FacilityId,
                eqDto.DisplayName,
                eqDto.Transform,
                eqDto.Parameters,
                eqDto.FlowsheetPosition2D);

            RestoreEquipment(proj, eq);
        }

        foreach (ProjectConnectionDto cDto in dto.Connections ?? [])
        {
            if (!proj.TryGetEquipment(cDto.FromEquipmentId, out _) || !proj.TryGetEquipment(cDto.ToEquipmentId, out _))
            {
                throw new InvalidDataException($"Project '{sourceLabel}' connection '{cDto.ConnectionId}' references missing equipment.");
            }

            ProjectConnection conn = new(
                cDto.ConnectionId,
                new StableId(cDto.FromEquipmentId),
                cDto.FromPortId,
                new StableId(cDto.ToEquipmentId),
                cDto.ToPortId,
                cDto.NetworkType,
                cDto.PipeCatalogId,
                cDto.NominalDiameterMm,
                cDto.InnerDiameterM,
                cDto.RoughnessM,
                cDto.RouteWaypoints ?? [],
                cDto.CalculatedLengthM,
                cDto.ElbowCount,
                cDto.ReducerCount,
                cDto.CalculatedMinorLossK,
                cDto.IsManualRoute,
                cDto.PipeRackElevationOffsetM);

            RestoreConnection(proj, conn);
        }

        proj.SetNextEntityCounterForLoad(Math.Max(dto.NextEntityCounter, proj.Equipments.Count + proj.Connections.Count + 1));
        return proj;
    }

    /// <summary>
    /// Unified compatibility loader handling M0 (0.1.0), M2 execution snapshots (0.2.0),
    /// and M3 editable projects (0.4.0) without conflating editable projects with runtime snapshots.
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
            IndustrialProject proj = DeserializeProject(json, catalog, sourcePath);
            return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.M3EditableEngineeringProject, schema, M3Project: proj);
        }

        HydraulicJsonStateStore legacyAndM2Store = new();
        CompatibleSnapshotEnvelope env = legacyAndM2Store.LoadAnyCompatible(sourcePath);
        if (env.IsLegacyM0Snapshot)
        {
            return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.LegacyM0SimulationSnapshot, env.DetectedSchemaVersion, LegacyM0Snapshot: env.LegacyM0Snapshot);
        }

        return new UnifiedCompatibleEnvelope(DetectedSaveArtifactKind.M2HydraulicExecutionSnapshot, env.DetectedSchemaVersion, M2HydraulicSnapshot: env.HydraulicM2Snapshot);
    }

    private static void RestoreFacility(IndustrialProject proj, FacilityUnit f) => proj.RestoreFacilityOnLoad(f);
    private static void RestoreEquipment(IndustrialProject proj, ProjectEquipment eq) => proj.RestoreEquipmentOnLoad(eq);
    private static void RestoreConnection(IndustrialProject proj, ProjectConnection conn) => proj.RestoreConnectionOnLoad(conn);
}
