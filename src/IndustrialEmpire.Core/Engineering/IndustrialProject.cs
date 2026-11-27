using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Core.Engineering;

public sealed record ControllerProjectConfig(
    string ControllerEquipmentId,
    double ScanHz = 2.0,
    PlcRunState InitialRunState = PlcRunState.Run,
    ControlOperationMode InitialMode = ControlOperationMode.Auto,
    OutputStopPolicy StopPolicy = OutputStopPolicy.SafeFallback,
    string? AssignedProgramId = null);

public sealed record Vec2D(double X, double Y)
{
    public static Vec2D Zero => new(0.0, 0.0);
}

public sealed record FacilityUnit(
    string FacilityId,
    string Name,
    Vec3D Origin,
    double WidthMeters = 36.0,
    double DepthMeters = 28.0);

/// <summary>
/// Editable installation & operational parameter overrides for a placed equipment instance.
/// Strictly separated from read-only catalog properties and calculated solver results.
/// </summary>
public sealed record EquipmentParameterOverrides(
    double? TankInitialVolumeM3 = null,
    double? TankCapacityOverrideM3 = null,
    bool? TankAllowOverflow = null,
    bool? PumpInitialRunning = null,
    double? PumpRelativeSpeed = null,
    bool? PumpPowered = null,
    double? ValveOpening = null,
    double? ConsumerDemandM3s = null,
    double? ConsumerRequiredPressurePa = null,
    double? ReservoirHeadM = null);

/// <summary>
/// Single-source-of-truth placed equipment entity inside an editable IndustrialProject.
/// FlowsheetPosition2D is strictly presentation-only and never modifies 3D Transform or physics.
/// </summary>
public sealed class ProjectEquipment
{
    public StableId Id { get; }
    public string CatalogId { get; }
    public string FacilityId { get; set; }
    public string DisplayName { get; set; }
    public SpatialTransform Transform { get; set; }
    public EquipmentParameterOverrides Parameters { get; set; }
    public Vec2D? FlowsheetPosition2D { get; set; }

    public double ElevationM => Transform.Position.Y;

    public ProjectEquipment(
        StableId id,
        string catalogId,
        string facilityId,
        string displayName,
        SpatialTransform transform,
        EquipmentParameterOverrides? parameters = null,
        Vec2D? flowsheetPosition2D = null)
    {
        if (string.IsNullOrWhiteSpace(catalogId)) throw new ArgumentException("CatalogId required.", nameof(catalogId));
        if (string.IsNullOrWhiteSpace(facilityId)) throw new ArgumentException("FacilityId required.", nameof(facilityId));
        if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("DisplayName required.", nameof(displayName));

        Id = id;
        CatalogId = catalogId.Trim();
        FacilityId = facilityId.Trim();
        DisplayName = displayName.Trim();
        Transform = transform;
        Parameters = parameters ?? new EquipmentParameterOverrides();
        FlowsheetPosition2D = flowsheetPosition2D;
    }

    public Vec3D GetWorldPortPosition(CatalogPortSpec port) => Transform.TransformLocalPoint(port.LocalOffsetVec);

    public Vec3D GetWorldPortDirection(CatalogPortSpec port)
    {
        Vec3D origin = Transform.TransformLocalPoint(Vec3D.Zero);
        Vec3D tip = Transform.TransformLocalPoint(port.LocalDirectionVec);
        Vec3D dir = tip - origin;
        double len = Math.Sqrt(dir.X * dir.X + dir.Y * dir.Y + dir.Z * dir.Z);
        return len > 1e-9 ? new Vec3D(dir.X / len, dir.Y / len, dir.Z / len) : new Vec3D(1, 0, 0);
    }

    public ProjectEquipment DeepClone() => new(
        Id,
        CatalogId,
        FacilityId,
        DisplayName,
        Transform,
        Parameters with { },
        FlowsheetPosition2D is not null ? FlowsheetPosition2D with { } : null);
}

/// <summary>
/// Authoritative routed connection (water pipe, electrical 400V cable, or instrument signal) between two validated ports.
/// Geometric route length feeds Darcy-Weisbach friction directly without double-counting endpoint elevations.
/// </summary>
public sealed class ProjectConnection
{
    public string ConnectionId { get; }
    public StableId FromEquipmentId { get; }
    public string FromPortId { get; }
    public StableId ToEquipmentId { get; }
    public string ToPortId { get; }
    public PortNetworkType NetworkType { get; }
    public string PipeCatalogId { get; set; }
    public int NominalDiameterMm { get; set; }
    public double InnerDiameterM { get; set; }
    public double RoughnessM { get; set; }
    public List<Vec3D> RouteWaypoints { get; set; }
    public double CalculatedLengthM { get; set; }
    public int ElbowCount { get; set; }
    public int ReducerCount { get; set; }
    public double CalculatedMinorLossK { get; set; }
    public bool IsManualRoute { get; set; }
    public double PipeRackElevationOffsetM { get; set; }

    public ProjectConnection(
        string connectionId,
        StableId fromEquipmentId,
        string fromPortId,
        StableId toEquipmentId,
        string toPortId,
        PortNetworkType networkType,
        string pipeCatalogId,
        int nominalDiameterMm,
        double innerDiameterM,
        double roughnessM,
        List<Vec3D> routeWaypoints,
        double calculatedLengthM,
        int elbowCount,
        int reducerCount,
        double calculatedMinorLossK,
        bool isManualRoute = false,
        double pipeRackElevationOffsetM = 0.0)
    {
        if (string.IsNullOrWhiteSpace(connectionId)) throw new ArgumentException("ConnectionId required.", nameof(connectionId));
        ConnectionId = connectionId.Trim();
        FromEquipmentId = fromEquipmentId;
        FromPortId = fromPortId.Trim();
        ToEquipmentId = toEquipmentId;
        ToPortId = toPortId.Trim();
        NetworkType = networkType;
        PipeCatalogId = pipeCatalogId;
        NominalDiameterMm = nominalDiameterMm;
        InnerDiameterM = innerDiameterM;
        RoughnessM = roughnessM;
        RouteWaypoints = routeWaypoints;
        CalculatedLengthM = calculatedLengthM;
        ElbowCount = elbowCount;
        ReducerCount = reducerCount;
        CalculatedMinorLossK = calculatedMinorLossK;
        IsManualRoute = isManualRoute;
        PipeRackElevationOffsetM = pipeRackElevationOffsetM;
    }

    public ProjectConnection DeepClone() => new(
        ConnectionId,
        FromEquipmentId,
        FromPortId,
        ToEquipmentId,
        ToPortId,
        NetworkType,
        PipeCatalogId,
        NominalDiameterMm,
        InnerDiameterM,
        RoughnessM,
        new List<Vec3D>(RouteWaypoints),
        CalculatedLengthM,
        ElbowCount,
        ReducerCount,
        CalculatedMinorLossK,
        IsManualRoute,
        PipeRackElevationOffsetM);
}

public sealed record ProjectViewSettings(
    bool ShowGrid = true,
    double SnapStepMeters = 0.5,
    double DefaultBuildElevationM = 0.0,
    string DefaultPipeCatalogId = "cat.pipe.steel_dn150");

/// <summary>
/// Single authoritative source of truth for an editable Industrial Empire engineering project (M3 0.4.0).
/// 3D AIR view, 2D Process Flowsheet, BOM, Engineering Assistant, and M2 ISC Hydraulics are all derived from this object.
/// </summary>
public sealed class IndustrialProject
{
    public const string CurrentSchemaVersion = "0.4.0-m3-project";
    public const string M4SchemaVersion = "0.5.0-m4-project";

    private readonly List<FacilityUnit> _facilities = [];
    private readonly List<ProjectEquipment> _equipments = [];
    private readonly List<ProjectConnection> _connections = [];
    private readonly List<FbdProgramDefinition> _programs = [];
    private readonly Dictionary<string, ControllerProjectConfig> _controllerConfigs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProjectEquipment> _equipById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProjectConnection> _connById = new(StringComparer.Ordinal);

    public StableId ProjectId { get; }
    public string Name { get; set; }
    public string Description { get; set; }
    public string SchemaVersion { get; }
    public double SiteWidthMeters { get; set; }
    public double SiteDepthMeters { get; set; }
    public ProjectViewSettings ViewSettings { get; set; }

    public long ProjectRevision { get; private set; } = 1;
    public long TopologyRevision { get; private set; } = 1;
    public long VisualOnlyRevision { get; private set; } = 1;
    public int NextEntityCounter { get; internal set; } = 1;

    public IReadOnlyList<FacilityUnit> Facilities => _facilities;
    public IReadOnlyList<ProjectEquipment> Equipments => _equipments;
    public IReadOnlyList<ProjectConnection> Connections => _connections;
    public IReadOnlyList<FbdProgramDefinition> Programs => _programs;
    public IReadOnlyDictionary<string, ControllerProjectConfig> ControllerConfigs => _controllerConfigs;

    public void AddOrReplaceProgram(FbdProgramDefinition program)
    {
        ArgumentNullException.ThrowIfNull(program);
        int idx = _programs.FindIndex(p => string.Equals(p.ProgramId, program.ProgramId, StringComparison.Ordinal));
        if (idx >= 0) _programs[idx] = program;
        else _programs.Add(program);
        BumpTopologyRevision();
    }

    public bool RemoveProgram(string programId)
    {
        int removed = _programs.RemoveAll(p => string.Equals(p.ProgramId, programId, StringComparison.Ordinal));
        if (removed > 0) BumpTopologyRevision();
        return removed > 0;
    }

    public FbdProgramDefinition? FindProgramForController(string controllerEquipmentId)
    {
        if (_controllerConfigs.TryGetValue(controllerEquipmentId, out ControllerProjectConfig? cfg)
            && !string.IsNullOrWhiteSpace(cfg.AssignedProgramId))
        {
            FbdProgramDefinition? assigned = _programs.FirstOrDefault(p => string.Equals(p.ProgramId, cfg.AssignedProgramId, StringComparison.Ordinal));
            if (assigned is not null) return assigned;
        }
        return _programs.FirstOrDefault(p => string.Equals(p.BoundControllerId, controllerEquipmentId, StringComparison.Ordinal));
    }

    public void SetControllerConfig(ControllerProjectConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        _controllerConfigs[config.ControllerEquipmentId] = config;
        BumpTopologyRevision();
    }

    public IndustrialProject(
        StableId projectId,
        string name,
        string description = "",
        double siteWidthMeters = 72.0,
        double siteDepthMeters = 56.0,
        ProjectViewSettings? viewSettings = null,
        string schemaVersion = CurrentSchemaVersion)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Project name required.", nameof(name));
        PhysicalValidation.RequirePositive(siteWidthMeters, nameof(siteWidthMeters));
        PhysicalValidation.RequirePositive(siteDepthMeters, nameof(siteDepthMeters));

        ProjectId = projectId;
        Name = name.Trim();
        Description = description ?? "";
        SchemaVersion = schemaVersion;
        SiteWidthMeters = siteWidthMeters;
        SiteDepthMeters = siteDepthMeters;
        ViewSettings = viewSettings ?? new ProjectViewSettings();
    }

    public static IndustrialProject CreateEmpty(string name = "Novo Projeto Industrial", string description = "")
    {
        IndustrialProject proj = new(
            new StableId($"proj.{Guid.NewGuid().ToString("N")[..8]}"),
            name,
            description);
        proj.AddFacilityInternal(new FacilityUnit("FAC-01", "Unidade Principal 01", Vec3D.Zero, 48.0, 36.0));
        return proj;
    }

    public bool TryGetEquipment(string equipmentId, out ProjectEquipment eq) => _equipById.TryGetValue(equipmentId, out eq!);
    public bool TryGetConnection(string connectionId, out ProjectConnection conn) => _connById.TryGetValue(connectionId, out conn!);

    public string AllocateNextEquipmentId(string prefix)
    {
        string clean = string.IsNullOrWhiteSpace(prefix) ? "eq" : prefix.ToLowerInvariant();
        while (true)
        {
            string candidate = $"{clean}.{NextEntityCounter++:000}";
            if (!_equipById.ContainsKey(candidate)) return candidate;
        }
    }

    public string AllocateNextConnectionId()
    {
        while (true)
        {
            string candidate = $"conn.{NextEntityCounter++:0000}";
            if (!_connById.ContainsKey(candidate)) return candidate;
        }
    }

    public string AllocateNextFacilityId()
    {
        int n = _facilities.Count + 1;
        while (_facilities.Any(f => string.Equals(f.FacilityId, $"FAC-{n:00}", StringComparison.Ordinal))) n++;
        return $"FAC-{n:00}";
    }

    internal void AddFacilityInternal(FacilityUnit fac)
    {
        if (_facilities.Any(f => string.Equals(f.FacilityId, fac.FacilityId, StringComparison.Ordinal)))
            throw new InvalidOperationException($"Facility '{fac.FacilityId}' already exists.");
        _facilities.Add(fac);
        BumpTopologyRevision();
    }

    internal void RemoveFacilityInternal(string facilityId)
    {
        int idx = _facilities.FindIndex(f => string.Equals(f.FacilityId, facilityId, StringComparison.Ordinal));
        if (idx >= 0)
        {
            _facilities.RemoveAt(idx);
            BumpTopologyRevision();
        }
    }

    internal void AddEquipmentInternal(ProjectEquipment eq)
    {
        if (_equipById.ContainsKey(eq.Id.Value))
            throw new InvalidOperationException($"Equipment '{eq.Id.Value}' already exists in project.");
        _equipments.Add(eq);
        _equipById[eq.Id.Value] = eq;
        BumpTopologyRevision();
    }

    internal bool RemoveEquipmentInternal(string equipmentId)
    {
        if (!_equipById.Remove(equipmentId)) return false;
        int idx = _equipments.FindIndex(e => string.Equals(e.Id.Value, equipmentId, StringComparison.Ordinal));
        if (idx >= 0) _equipments.RemoveAt(idx);
        BumpTopologyRevision();
        return true;
    }

    internal void AddConnectionInternal(ProjectConnection conn)
    {
        if (_connById.ContainsKey(conn.ConnectionId))
            throw new InvalidOperationException($"Connection '{conn.ConnectionId}' already exists.");
        _connections.Add(conn);
        _connById[conn.ConnectionId] = conn;
        BumpTopologyRevision();
    }

    internal bool RemoveConnectionInternal(string connectionId)
    {
        if (!_connById.Remove(connectionId)) return false;
        int idx = _connections.FindIndex(c => string.Equals(c.ConnectionId, connectionId, StringComparison.Ordinal));
        if (idx >= 0) _connections.RemoveAt(idx);
        BumpTopologyRevision();
        return true;
    }

    internal void BumpTopologyRevision()
    {
        ProjectRevision++;
        TopologyRevision++;
    }

    internal void BumpVisualOnlyRevision()
    {
        ProjectRevision++;
        VisualOnlyRevision++;
    }

    public void RestoreFacilityOnLoad(FacilityUnit fac) => AddFacilityInternal(fac);
    public void RestoreEquipmentOnLoad(ProjectEquipment eq) => AddEquipmentInternal(eq);
    public void RestoreConnectionOnLoad(ProjectConnection conn) => AddConnectionInternal(conn);
    public void SetNextEntityCounterForLoad(int value) => NextEntityCounter = Math.Max(1, value);

    public IReadOnlyList<ProjectConnection> GetConnectionsForEquipment(string equipmentId) =>
        _connections.Where(c =>
            string.Equals(c.FromEquipmentId.Value, equipmentId, StringComparison.Ordinal)
            || string.Equals(c.ToEquipmentId.Value, equipmentId, StringComparison.Ordinal)).ToList();

    public IndustrialProject Duplicate(string newName)
    {
        IndustrialProject copy = new(
            new StableId($"proj.{Guid.NewGuid().ToString("N")[..8]}"),
            newName,
            Description,
            SiteWidthMeters,
            SiteDepthMeters,
            ViewSettings with { },
            SchemaVersion)
        {
            NextEntityCounter = NextEntityCounter
        };

        foreach (FacilityUnit f in _facilities) copy.AddFacilityInternal(f with { });
        foreach (ProjectEquipment eq in _equipments) copy.AddEquipmentInternal(eq.DeepClone());
        foreach (ProjectConnection c in _connections) copy.AddConnectionInternal(c.DeepClone());
        foreach (FbdProgramDefinition pr in _programs) copy._programs.Add(pr.DeepClone());
        foreach (var kv in _controllerConfigs) copy._controllerConfigs[kv.Key] = kv.Value with { };
        return copy;
    }

    public string ComputeCanonicalDigest()
    {
        StringBuilder sb = new();
        sb.Append("schema=").Append(SchemaVersion).Append('\n');
        sb.Append("name=").Append(Name).Append('\n');
        foreach (ProjectEquipment eq in _equipments.OrderBy(e => e.Id.Value, StringComparer.Ordinal))
        {
            sb.Append("eq=").Append(eq.Id.Value).Append('|').Append(eq.CatalogId).Append('|').Append(eq.FacilityId).Append('|')
                .Append(eq.Transform.Position.X.ToString("G12", CultureInfo.InvariantCulture)).Append(',')
                .Append(eq.Transform.Position.Y.ToString("G12", CultureInfo.InvariantCulture)).Append(',')
                .Append(eq.Transform.Position.Z.ToString("G12", CultureInfo.InvariantCulture)).Append('|')
                .Append(eq.Transform.RotationDeg.Y.ToString("G12", CultureInfo.InvariantCulture)).Append('\n');
        }
        foreach (ProjectConnection c in _connections.OrderBy(x => x.ConnectionId, StringComparer.Ordinal))
        {
            sb.Append("conn=").Append(c.ConnectionId).Append('|').Append(c.FromEquipmentId.Value).Append(':').Append(c.FromPortId)
                .Append("->").Append(c.ToEquipmentId.Value).Append(':').Append(c.ToPortId).Append('|')
                .Append(c.PipeCatalogId).Append('|').Append(c.CalculatedLengthM.ToString("G12", CultureInfo.InvariantCulture)).Append('\n');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sb.ToString()))).ToLowerInvariant();
    }
}

public sealed record PortCompatibilityResult(
    bool IsValid,
    bool RequiresReducer,
    string ReasonCode,
    string MessagePt,
    string MessageEn,
    string? SuggestionPt = null,
    string? SuggestionEn = null);

public sealed record PipeRouteResult(
    IReadOnlyList<Vec3D> Waypoints,
    double TotalLengthM,
    int ElbowCount,
    int ReducerCount,
    double CalculatedMinorLossK,
    bool HasVisualOverlapWarning,
    string? WarningMessage);

/// <summary>
/// Deterministic port compatibility validator and orthogonal 3D Manhattan pipe router.
/// Computes real geometric length, bends, and minor losses while avoiding double-counting static elevation.
/// </summary>
public static class PortCompatibilityAndRouter
{
    public const double Elbow90MinorLossK = 0.45;
    public const double ReducerMinorLossK = 0.35;
    public const double ConnectionEntryExitK = 0.25;

    public static PortCompatibilityResult ValidateConnection(
        IndustrialProject project,
        IndustrialCatalog catalog,
        string fromEqId,
        string fromPortId,
        string toEqId,
        string toPortId,
        string? pipeCatalogId = null)
    {
        if (string.Equals(fromEqId, toEqId, StringComparison.Ordinal))
        {
            return new(false, false, "SELF_CONNECTION",
                "Não é possível conectar um equipamento a ele mesmo.",
                "Cannot connect an equipment to itself.",
                "Selecione uma porta de destino em outro equipamento.",
                "Select a destination port on a different equipment.");
        }

        if (!project.TryGetEquipment(fromEqId, out ProjectEquipment fromEq) || !project.TryGetEquipment(toEqId, out ProjectEquipment toEq))
        {
            return new(false, false, "MISSING_EQUIPMENT",
                "Equipamento de origem ou destino não existe no projeto.",
                "Source or destination equipment does not exist in project.");
        }

        if (!catalog.TryGetItem(fromEq.CatalogId, out CatalogItemDefinition fromCat) || !catalog.TryGetItem(toEq.CatalogId, out CatalogItemDefinition toCat))
        {
            return new(false, false, "MISSING_CATALOG",
                "Definição de catálogo ausente.", "Missing catalog definition.");
        }

        if (!fromCat.TryGetPort(fromPortId, out CatalogPortSpec pFrom) || !toCat.TryGetPort(toPortId, out CatalogPortSpec pTo))
        {
            return new(false, false, "MISSING_PORT",
                "Porta especificada não existe no equipamento.", "Specified port does not exist on equipment.");
        }

        if (pFrom.NetworkType != pTo.NetworkType)
        {
            return new(false, false, "NETWORK_MISMATCH",
                $"Redes incompatíveis: porta '{fromPortId}' ({pFrom.NetworkType}) não conecta com '{toPortId}' ({pTo.NetworkType}).",
                $"Incompatible network types: port '{fromPortId}' ({pFrom.NetworkType}) cannot connect to '{toPortId}' ({pTo.NetworkType}).",
                "Conecte portas da mesma rede (Água↔Água, Energia↔Energia, Sinal↔Sinal).",
                "Connect ports of matching network type (Water↔Water, Power↔Power, Signal↔Signal).");
        }

        // Direction compatibility: reject Inlet->Inlet or Outlet->Outlet (Bidirectional & Signal allowed)
        bool dirBad = (pFrom.Direction == PortConnectionDirection.Inlet && pTo.Direction == PortConnectionDirection.Inlet)
                   || (pFrom.Direction == PortConnectionDirection.Outlet && pTo.Direction == PortConnectionDirection.Outlet);
        if (dirBad)
        {
            return new(false, false, "DIRECTION_MISMATCH",
                $"Sentido incompatível: ambas as portas são '{pFrom.Direction}'.",
                $"Incompatible port directions: both ports are '{pFrom.Direction}'.",
                "Conecte uma saída (Outlet) a uma entrada (Inlet) ou use porta bidirecional / Tê distribuidor.",
                "Connect an Outlet port to an Inlet port, or use a bidirectional port / 3-way Tee manifold.");
        }

        // Prevent duplicate connection between the same port pair or re-using an occupied non-shared port
        foreach (ProjectConnection existing in project.Connections)
        {
            bool samePair = (existing.FromEquipmentId.Value == fromEqId && existing.FromPortId == fromPortId && existing.ToEquipmentId.Value == toEqId && existing.ToPortId == toPortId)
                         || (existing.FromEquipmentId.Value == toEqId && existing.FromPortId == toPortId && existing.ToEquipmentId.Value == fromEqId && existing.ToPortId == fromPortId);
            if (samePair)
            {
                return new(false, false, "DUPLICATE_CONNECTION",
                    "Esta conexão entre as mesmas portas já existe.",
                    "A connection between these exact ports already exists.");
            }

            // Physical single-flange water ports allow 1 pipe (use a 3-Way Tee Manifold to branch!)
            if (pFrom.NetworkType == PortNetworkType.Water)
            {
                bool fromBusy = (existing.FromEquipmentId.Value == fromEqId && existing.FromPortId == fromPortId)
                             || (existing.ToEquipmentId.Value == fromEqId && existing.ToPortId == fromPortId);
                bool toBusy = (existing.FromEquipmentId.Value == toEqId && existing.FromPortId == toPortId)
                           || (existing.ToEquipmentId.Value == toEqId && existing.ToPortId == toPortId);
                if (fromBusy || toBusy)
                {
                    return new(false, false, "PORT_OCCUPIED",
                        "Uma das portas hidráulicas já está conectada.",
                        "One of the hydraulic ports is already occupied.",
                        "Insira um Tê / Manifold Distribuidor (TEE-150) para ramificar a linha.",
                        "Place a 3-Way Distribution Tee (TEE-150) to branch the pipeline.");
                }
            }
        }

        bool needsReducer = false;
        if (pFrom.NetworkType == PortNetworkType.Water)
        {
            int pipeDn = pFrom.NominalDiameterMm;
            if (!string.IsNullOrWhiteSpace(pipeCatalogId) && catalog.TryGetItem(pipeCatalogId, out CatalogItemDefinition pipeItem))
            {
                pipeDn = pipeItem.NominalDiameterMm;
            }
            needsReducer = (pFrom.NominalDiameterMm != pipeDn) || (pTo.NominalDiameterMm != pipeDn);
        }

        return new(true, needsReducer, needsReducer ? "OK_WITH_REDUCER" : "OK",
            needsReducer ? "Conexão válida com inserção automática de redução concêntrica." : "Conexão válida e compatível.",
            needsReducer ? "Valid connection with automatic concentric reducer insertion." : "Valid and compatible connection.");
    }

    public static PipeRouteResult ComputeOrthogonalRoute(
        IndustrialProject project,
        IndustrialCatalog catalog,
        ProjectEquipment fromEq,
        CatalogPortSpec fromPort,
        ProjectEquipment toEq,
        CatalogPortSpec toPort,
        int pipeNominalDiameterMm,
        double minorLossPerElbowK = Elbow90MinorLossK,
        double rackElevationOffsetM = 0.0,
        IReadOnlyList<Vec3D>? manualInteriorWaypoints = null)
    {
        Vec3D pStart = fromEq.GetWorldPortPosition(fromPort);
        Vec3D pEnd = toEq.GetWorldPortPosition(toPort);
        Vec3D dStart = fromEq.GetWorldPortDirection(fromPort);
        Vec3D dEnd = toEq.GetWorldPortDirection(toPort);

        List<Vec3D> rawPoints = [pStart];

        if (manualInteriorWaypoints is not null && manualInteriorWaypoints.Count > 0)
        {
            rawPoints.AddRange(manualInteriorWaypoints);
            rawPoints.Add(pEnd);
        }
        else
        {
            // Mandatory straight flange departure stub (0.45 m) matching industrial CAD practice
            const double stubLen = 0.45;
            Vec3D s1 = new(pStart.X + dStart.X * stubLen, pStart.Y + dStart.Y * stubLen, pStart.Z + dStart.Z * stubLen);
            Vec3D s2 = new(pEnd.X + dEnd.X * stubLen, pEnd.Y + dEnd.Y * stubLen, pEnd.Z + dEnd.Z * stubLen);
            rawPoints.Add(s1);

            double travelY = rackElevationOffsetM > 0.05
                ? Math.Max(s1.Y, s2.Y) + rackElevationOffsetM
                : s1.Y;

            // Step vertically to travel plane if needed
            Vec3D cur = s1;
            if (Math.Abs(travelY - cur.Y) > 0.02)
            {
                cur = new Vec3D(cur.X, travelY, cur.Z);
                rawPoints.Add(cur);
            }

            // Orthogonal Manhattan routing in XZ plane (X first, then Z, or Z-mid Z-shape if opposing)
            double dx = s2.X - cur.X;
            double dz = s2.Z - cur.Z;
            if (Math.Abs(dx) > 0.02 && Math.Abs(dz) > 0.02)
            {
                double midX = cur.X + dx * 0.5;
                Vec3D m1 = new(midX, travelY, cur.Z);
                Vec3D m2 = new(midX, travelY, s2.Z);
                rawPoints.Add(m1);
                rawPoints.Add(m2);
                cur = m2;
            }
            else
            {
                Vec3D corner = new(s2.X, travelY, s2.Z);
                rawPoints.Add(corner);
                cur = corner;
            }

            // Align X/Z before vertical drop to end stub
            if (Math.Abs(cur.X - s2.X) > 0.02)
            {
                cur = new Vec3D(s2.X, cur.Y, cur.Z);
                rawPoints.Add(cur);
            }
            if (Math.Abs(cur.Z - s2.Z) > 0.02)
            {
                cur = new Vec3D(cur.X, cur.Y, s2.Z);
                rawPoints.Add(cur);
            }

            rawPoints.Add(s2);
            rawPoints.Add(pEnd);
        }

        // Simplify collinear and near-zero duplicate waypoints deterministically
        List<Vec3D> clean = SimplifyWaypoints(rawPoints);

        double totalLen = 0.0;
        int elbows = 0;
        for (int i = 0; i < clean.Count - 1; i++)
        {
            totalLen += clean[i].DistanceTo(clean[i + 1]);
            if (i > 0)
            {
                Vec3D v1 = Normalize(clean[i] - clean[i - 1]);
                Vec3D v2 = Normalize(clean[i + 1] - clean[i]);
                double dot = v1.X * v2.X + v1.Y * v2.Y + v1.Z * v2.Z;
                if (dot < 0.92) elbows++;
            }
        }

        // Minimum physical spool length (0.25 m) so ultra-close flanged joints remain well-conditioned in Darcy-Weisbach
        totalLen = Math.Max(totalLen, 0.25);

        int reducers = 0;
        if (fromPort.NetworkType == PortNetworkType.Water)
        {
            if (fromPort.NominalDiameterMm != pipeNominalDiameterMm) reducers++;
            if (toPort.NominalDiameterMm != pipeNominalDiameterMm) reducers++;
        }

        double minorK = fromPort.NetworkType == PortNetworkType.Water
            ? ConnectionEntryExitK + elbows * minorLossPerElbowK + reducers * ReducerMinorLossK
            : 0.0;

        // Basic visual overlap check against third-party equipment bounding spheres (warning only, distinct from physical incompatibility)
        bool visualOverlap = false;
        string? warnMsg = null;
        foreach (ProjectEquipment other in project.Equipments)
        {
            if (other.Id.Value == fromEq.Id.Value || other.Id.Value == toEq.Id.Value) continue;
            if (!catalog.TryGetItem(other.CatalogId, out CatalogItemDefinition otherCat)) continue;
            if (otherCat.PhysicalRole == PhysicalEquipmentRole.StructuralOnly) continue;

            Vec3D center = other.Transform.TransformLocalPoint(otherCat.BoundsCenterVec);
            double rad = otherCat.BoundingRadiusMeters * 0.65;
            for (int i = 0; i < clean.Count - 1; i++)
            {
                if (DistancePointToSegment(center, clean[i], clean[i + 1]) < rad)
                {
                    visualOverlap = true;
                    warnMsg = $"Visual clearance warning: pipe route passes close to '{other.DisplayName}'.";
                    break;
                }
            }
            if (visualOverlap) break;
        }

        return new PipeRouteResult(clean, totalLen, elbows, reducers, minorK, visualOverlap, warnMsg);
    }

    public static bool CheckEquipmentOverlap(
        IndustrialProject project,
        IndustrialCatalog catalog,
        string candidateCatalogId,
        Vec3D candidatePosition,
        string? ignoreEquipmentId,
        out string? overlappingName)
    {
        overlappingName = null;
        if (!catalog.TryGetItem(candidateCatalogId, out CatalogItemDefinition candCat)) return false;
        if (candCat.PhysicalRole == PhysicalEquipmentRole.StructuralOnly) return false;

        double rA = candCat.BoundingRadiusMeters * 0.72;
        foreach (ProjectEquipment other in project.Equipments)
        {
            if (ignoreEquipmentId is not null && string.Equals(other.Id.Value, ignoreEquipmentId, StringComparison.Ordinal)) continue;
            if (!catalog.TryGetItem(other.CatalogId, out CatalogItemDefinition otherCat)) continue;
            if (otherCat.PhysicalRole == PhysicalEquipmentRole.StructuralOnly) continue;

            double rB = otherCat.BoundingRadiusMeters * 0.72;
            double dx = candidatePosition.X - other.Transform.Position.X;
            double dz = candidatePosition.Z - other.Transform.Position.Z;
            double dy = Math.Abs(candidatePosition.Y - other.Transform.Position.Y);
            if (dy < 2.2 && Math.Sqrt(dx * dx + dz * dz) < (rA + rB) * 0.75)
            {
                overlappingName = other.DisplayName;
                return true;
            }
        }
        return false;
    }

    private static List<Vec3D> SimplifyWaypoints(List<Vec3D> pts)
    {
        List<Vec3D> dedup = [];
        for (int i = 0; i < pts.Count; i++)
        {
            if (dedup.Count == 0 || dedup[^1].DistanceTo(pts[i]) > 0.02)
            {
                dedup.Add(pts[i]);
            }
        }
        if (dedup.Count <= 2) return dedup;

        List<Vec3D> result = [dedup[0]];
        for (int i = 1; i < dedup.Count - 1; i++)
        {
            Vec3D v1 = Normalize(dedup[i] - result[^1]);
            Vec3D v2 = Normalize(dedup[i + 1] - dedup[i]);
            double dot = v1.X * v2.X + v1.Y * v2.Y + v1.Z * v2.Z;
            if (dot < 0.998) result.Add(dedup[i]);
        }
        result.Add(dedup[^1]);
        return result;
    }

    private static Vec3D Normalize(Vec3D v)
    {
        double len = Math.Sqrt(v.X * v.X + v.Y * v.Y + v.Z * v.Z);
        return len > 1e-9 ? new Vec3D(v.X / len, v.Y / len, v.Z / len) : new Vec3D(1, 0, 0);
    }

    private static double DistancePointToSegment(Vec3D p, Vec3D a, Vec3D b)
    {
        Vec3D ab = b - a;
        double lenSq = ab.X * ab.X + ab.Y * ab.Y + ab.Z * ab.Z;
        if (lenSq <= 1e-9) return p.DistanceTo(a);
        double t = ((p.X - a.X) * ab.X + (p.Y - a.Y) * ab.Y + (p.Z - a.Z) * ab.Z) / lenSq;
        t = Math.Clamp(t, 0.0, 1.0);
        Vec3D proj = new(a.X + t * ab.X, a.Y + t * ab.Y, a.Z + t * ab.Z);
        return p.DistanceTo(proj);
    }
}
