using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Core.Engineering;

public sealed record EditorCommandResult(
    bool Succeeded,
    string ErrorCode,
    string Message,
    string? AffectedEntityId = null,
    bool TopologyChanged = false,
    string? Warning = null)
{
    public static EditorCommandResult Ok(string message, string? entityId = null, bool topologyChanged = true, string? warning = null) =>
        new(true, "OK", message, entityId, topologyChanged, warning);

    public static EditorCommandResult Fail(string errorCode, string message) =>
        new(false, errorCode, message, null, false, null);
}

public interface IProjectEditCommand
{
    string Description { get; }
    bool AffectsTopology { get; }
    EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog);
    void Undo(IndustrialProject project, IndustrialCatalog catalog);
}

/// <summary>
/// Transactional Command History manager for IndustrialProject editing.
/// Guarantees atomic validation before commit, full multi-step Undo/Redo (including cascade removal
/// of dependent connections and automatic pipe re-routing), and zero partial corruption on error.
/// </summary>
public sealed class TransactionalProjectEditor
{
    private const int MaxUndoDepth = 200;

    private readonly Stack<IProjectEditCommand> _undoStack = new();
    private readonly Stack<IProjectEditCommand> _redoStack = new();

    public IndustrialProject Project { get; private set; }
    public IndustrialCatalog Catalog { get; }
    public bool CanUndo => _undoStack.Count > 0;
    public bool CanRedo => _redoStack.Count > 0;
    public int UndoCount => _undoStack.Count;
    public int RedoCount => _redoStack.Count;

    public TransactionalProjectEditor(IndustrialProject project, IndustrialCatalog catalog)
    {
        Project = project ?? throw new ArgumentNullException(nameof(project));
        Catalog = catalog ?? throw new ArgumentNullException(nameof(catalog));
    }

    public void ReplaceProject(IndustrialProject newProject)
    {
        Project = newProject ?? throw new ArgumentNullException(nameof(newProject));
        _undoStack.Clear();
        _redoStack.Clear();
    }

    public EditorCommandResult Execute(IProjectEditCommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        EditorCommandResult result = command.Execute(Project, Catalog);
        if (!result.Succeeded)
        {
            return result;
        }

        _undoStack.Push(command);
        _redoStack.Clear();

        if (_undoStack.Count > MaxUndoDepth)
        {
            IProjectEditCommand[] keep = _undoStack.Take(MaxUndoDepth).Reverse().ToArray();
            _undoStack.Clear();
            foreach (IProjectEditCommand c in keep) _undoStack.Push(c);
        }

        return result;
    }

    public EditorCommandResult Undo()
    {
        if (_undoStack.Count == 0)
        {
            return EditorCommandResult.Fail("NOTHING_TO_UNDO", "Undo stack is empty.");
        }

        IProjectEditCommand cmd = _undoStack.Pop();
        cmd.Undo(Project, Catalog);
        _redoStack.Push(cmd);
        return EditorCommandResult.Ok($"Undone: {cmd.Description}", topologyChanged: cmd.AffectsTopology);
    }

    public EditorCommandResult Redo()
    {
        if (_redoStack.Count == 0)
        {
            return EditorCommandResult.Fail("NOTHING_TO_REDO", "Redo stack is empty.");
        }

        IProjectEditCommand cmd = _redoStack.Pop();
        EditorCommandResult res = cmd.Execute(Project, Catalog);
        if (!res.Succeeded)
        {
            return res;
        }

        _undoStack.Push(cmd);
        return EditorCommandResult.Ok($"Redone: {cmd.Description}", res.AffectedEntityId, cmd.AffectsTopology, res.Warning);
    }

    public void ClearHistory()
    {
        _undoStack.Clear();
        _redoStack.Clear();
    }
}

public sealed class AddEquipmentCommand : IProjectEditCommand
{
    private readonly string _catalogId;
    private readonly string _facilityId;
    private readonly string? _customName;
    private readonly SpatialTransform _transform;
    private readonly EquipmentParameterOverrides? _parameters;
    private readonly string? _explicitId;
    private ProjectEquipment? _created;

    public string Description => $"Add equipment '{_catalogId}'";
    public bool AffectsTopology => true;

    public AddEquipmentCommand(
        string catalogId,
        string facilityId,
        SpatialTransform transform,
        string? customName = null,
        EquipmentParameterOverrides? parameters = null,
        string? explicitId = null)
    {
        _catalogId = catalogId;
        _facilityId = facilityId;
        _transform = transform;
        _customName = customName;
        _parameters = parameters;
        _explicitId = explicitId;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!catalog.TryGetItem(_catalogId, out CatalogItemDefinition item))
        {
            return EditorCommandResult.Fail("UNKNOWN_CATALOG", $"Catalog item '{_catalogId}' not found.");
        }

        if (item.PhysicalRole == PhysicalEquipmentRole.Pipe || item.PhysicalRole == PhysicalEquipmentRole.Fitting)
        {
            return EditorCommandResult.Fail("NOT_PLACEABLE", $"Item '{_catalogId}' is routed via pipe connections, not placed standalone.");
        }

        if (!double.IsFinite(_transform.Position.X) || !double.IsFinite(_transform.Position.Y) || !double.IsFinite(_transform.Position.Z))
        {
            return EditorCommandResult.Fail("INVALID_TRANSFORM", "Equipment position must be finite.");
        }

        string facId = string.IsNullOrWhiteSpace(_facilityId)
            ? (project.Facilities.FirstOrDefault()?.FacilityId ?? "FAC-01")
            : _facilityId;

        bool overlaps = PortCompatibilityAndRouter.CheckEquipmentOverlap(project, catalog, _catalogId, _transform.Position, null, out string? overlapName);
        string? warn = overlaps ? $"Spatial proximity warning: close to '{overlapName}'." : null;

        if (_created is null)
        {
            string prefix = item.PhysicalRole.ToString().ToLowerInvariant();
            string eqId = !string.IsNullOrWhiteSpace(_explicitId) ? _explicitId : project.AllocateNextEquipmentId(prefix);
            string displayName = !string.IsNullOrWhiteSpace(_customName) ? _customName! : $"{item.CommercialModel.Split(' ')[0]}-{eqId.Split('.').Last()}";
            SpatialTransform finalTransform = new(_transform.Position, _transform.RotationDeg, item.VisualScaleVec);
            _created = new ProjectEquipment(new StableId(eqId), _catalogId, facId, displayName, finalTransform, _parameters);
        }

        project.AddEquipmentInternal(_created);
        return EditorCommandResult.Ok($"Added {_created.DisplayName}", _created.Id.Value, topologyChanged: true, warning: warn);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_created is not null)
        {
            project.RemoveEquipmentInternal(_created.Id.Value);
        }
    }
}

public sealed class RemoveEquipmentCommand : IProjectEditCommand
{
    private readonly string _equipmentId;
    private ProjectEquipment? _removedEquipment;
    private List<ProjectConnection> _removedConnections = [];

    public string Description => $"Remove equipment '{_equipmentId}'";
    public bool AffectsTopology => true;

    public RemoveEquipmentCommand(string equipmentId)
    {
        _equipmentId = equipmentId;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
        {
            return EditorCommandResult.Fail("NOT_FOUND", $"Equipment '{_equipmentId}' not found.");
        }

        _removedEquipment = eq.DeepClone();
        _removedConnections = project.GetConnectionsForEquipment(_equipmentId).Select(c => c.DeepClone()).ToList();

        // Transactional cascade: remove all dependent connections explicitly first, then remove equipment
        foreach (ProjectConnection conn in _removedConnections)
        {
            project.RemoveConnectionInternal(conn.ConnectionId);
        }
        project.RemoveEquipmentInternal(_equipmentId);

        return EditorCommandResult.Ok($"Removed '{eq.DisplayName}' and {_removedConnections.Count} dependent connection(s).", _equipmentId, topologyChanged: true);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_removedEquipment is null) return;
        project.AddEquipmentInternal(_removedEquipment.DeepClone());
        foreach (ProjectConnection conn in _removedConnections)
        {
            project.AddConnectionInternal(conn.DeepClone());
        }
    }
}

public sealed class MoveOrRotateEquipmentCommand : IProjectEditCommand
{
    private readonly string _equipmentId;
    private readonly Vec3D _newPosition;
    private readonly double _newYawDeg;
    private SpatialTransform _oldTransform;
    private Dictionary<string, (List<Vec3D> Waypoints, double Len, int Elbows, int Reducers, double MinorK)> _oldRoutes = new();

    public string Description => $"Move/Rotate '{_equipmentId}'";
    public bool AffectsTopology => true;

    public MoveOrRotateEquipmentCommand(string equipmentId, Vec3D newPosition, double newYawDeg)
    {
        _equipmentId = equipmentId;
        _newPosition = newPosition;
        _newYawDeg = newYawDeg;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
        {
            return EditorCommandResult.Fail("NOT_FOUND", $"Equipment '{_equipmentId}' not found.");
        }

        if (!double.IsFinite(_newPosition.X) || !double.IsFinite(_newPosition.Y) || !double.IsFinite(_newPosition.Z) || !double.IsFinite(_newYawDeg))
        {
            return EditorCommandResult.Fail("INVALID_TRANSFORM", "Target position and yaw must be finite.");
        }

        _oldTransform = eq.Transform;
        _oldRoutes.Clear();

        eq.Transform = new SpatialTransform(_newPosition, new Vec3D(0.0, _newYawDeg, 0.0), _oldTransform.Scale);

        // Re-route every connected pipe deterministically so geometric length & elbows remain authoritative!
        foreach (ProjectConnection conn in project.GetConnectionsForEquipment(_equipmentId))
        {
            _oldRoutes[conn.ConnectionId] = (new List<Vec3D>(conn.RouteWaypoints), conn.CalculatedLengthM, conn.ElbowCount, conn.ReducerCount, conn.CalculatedMinorLossK);
            RecomputeRouteInPlace(project, catalog, conn);
        }

        project.BumpTopologyRevision();
        bool overlaps = PortCompatibilityAndRouter.CheckEquipmentOverlap(project, catalog, eq.CatalogId, _newPosition, _equipmentId, out string? overlapName);
        return EditorCommandResult.Ok($"Transformed '{eq.DisplayName}'", _equipmentId, topologyChanged: true, warning: overlaps ? $"Close to '{overlapName}'." : null);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetEquipment(_equipmentId, out ProjectEquipment eq)) return;
        eq.Transform = _oldTransform;
        foreach (var kv in _oldRoutes)
        {
            if (project.TryGetConnection(kv.Key, out ProjectConnection conn))
            {
                conn.RouteWaypoints = new List<Vec3D>(kv.Value.Waypoints);
                conn.CalculatedLengthM = kv.Value.Len;
                conn.ElbowCount = kv.Value.Elbows;
                conn.ReducerCount = kv.Value.Reducers;
                conn.CalculatedMinorLossK = kv.Value.MinorK;
            }
        }
        project.BumpTopologyRevision();
    }

    internal static void RecomputeRouteInPlace(IndustrialProject project, IndustrialCatalog catalog, ProjectConnection conn)
    {
        if (!project.TryGetEquipment(conn.FromEquipmentId.Value, out ProjectEquipment fromEq)
            || !project.TryGetEquipment(conn.ToEquipmentId.Value, out ProjectEquipment toEq)
            || !catalog.TryGetItem(fromEq.CatalogId, out CatalogItemDefinition fromCat)
            || !catalog.TryGetItem(toEq.CatalogId, out CatalogItemDefinition toCat)
            || !fromCat.TryGetPort(conn.FromPortId, out CatalogPortSpec fromPort)
            || !toCat.TryGetPort(conn.ToPortId, out CatalogPortSpec toPort))
        {
            return;
        }

        double elbowK = catalog.TryGetItem(conn.PipeCatalogId, out CatalogItemDefinition pipeCat) && pipeCat.PipeDefaults is not null
            ? pipeCat.PipeDefaults.MinorLossPerElbowK
            : PortCompatibilityAndRouter.Elbow90MinorLossK;

        PipeRouteResult route = PortCompatibilityAndRouter.ComputeOrthogonalRoute(
            project, catalog, fromEq, fromPort, toEq, toPort, conn.NominalDiameterMm, elbowK, conn.PipeRackElevationOffsetM);

        conn.RouteWaypoints = new List<Vec3D>(route.Waypoints);
        conn.CalculatedLengthM = route.TotalLengthM;
        conn.ElbowCount = route.ElbowCount;
        conn.ReducerCount = route.ReducerCount;
        conn.CalculatedMinorLossK = route.CalculatedMinorLossK;
    }
}

public sealed class RenameEquipmentCommand : IProjectEditCommand
{
    private readonly string _equipmentId;
    private readonly string _newName;
    private string _oldName = "";

    public string Description => $"Rename '{_equipmentId}' to '{_newName}'";
    public bool AffectsTopology => false;

    public RenameEquipmentCommand(string equipmentId, string newName)
    {
        _equipmentId = equipmentId;
        _newName = newName;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(_newName))
        {
            return EditorCommandResult.Fail("INVALID_NAME", "Equipment name cannot be empty.");
        }
        if (!project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
        {
            return EditorCommandResult.Fail("NOT_FOUND", $"Equipment '{_equipmentId}' not found.");
        }

        _oldName = eq.DisplayName;
        eq.DisplayName = _newName.Trim();
        project.BumpVisualOnlyRevision();
        return EditorCommandResult.Ok($"Renamed to '{eq.DisplayName}'", _equipmentId, topologyChanged: false);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
        {
            eq.DisplayName = _oldName;
            project.BumpVisualOnlyRevision();
        }
    }
}

public sealed class UpdateEquipmentPropertiesCommand : IProjectEditCommand
{
    private readonly string _equipmentId;
    private readonly EquipmentParameterOverrides _newParams;
    private EquipmentParameterOverrides _oldParams = new();

    public string Description => $"Update properties of '{_equipmentId}'";
    public bool AffectsTopology => true;

    public UpdateEquipmentPropertiesCommand(string equipmentId, EquipmentParameterOverrides newParams)
    {
        _equipmentId = equipmentId;
        _newParams = newParams;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
        {
            return EditorCommandResult.Fail("NOT_FOUND", $"Equipment '{_equipmentId}' not found.");
        }

        CatalogItemDefinition cat = catalog.GetRequired(eq.CatalogId);
        // Validate physical bounds strictly before mutating state!
        if (_newParams.TankCapacityOverrideM3.HasValue && (!double.IsFinite(_newParams.TankCapacityOverrideM3.Value) || _newParams.TankCapacityOverrideM3.Value <= 0.1))
            return EditorCommandResult.Fail("INVALID_PARAM", "Tank capacity must be > 0.1 m³.");

        if (cat.PhysicalRole == PhysicalEquipmentRole.Tank && cat.TankDefaults is not null)
        {
            double cap = _newParams.TankCapacityOverrideM3 ?? (cat.TankDefaults.CrossSectionAreaM2 * cat.TankDefaults.MaxHeightM);
            double initV = _newParams.TankInitialVolumeM3 ?? cat.TankDefaults.InitialVolumeM3;
            if (!double.IsFinite(initV) || initV < 0.0 || initV > cap + 1e-6)
                return EditorCommandResult.Fail("INVALID_PARAM", $"Initial tank volume ({initV:F2} m³) must lie within [0, {cap:F2}] m³.");
        }

        if (_newParams.PumpRelativeSpeed.HasValue && (!double.IsFinite(_newParams.PumpRelativeSpeed.Value) || _newParams.PumpRelativeSpeed.Value < 0.25 || _newParams.PumpRelativeSpeed.Value > 1.20))
            return EditorCommandResult.Fail("INVALID_PARAM", "Pump relative speed must lie within [0.25, 1.20].");

        if (_newParams.ValveOpening.HasValue && (!double.IsFinite(_newParams.ValveOpening.Value) || _newParams.ValveOpening.Value < 0.0 || _newParams.ValveOpening.Value > 1.0))
            return EditorCommandResult.Fail("INVALID_PARAM", "Valve opening must lie within [0.0, 1.0].");

        if (_newParams.ConsumerDemandM3s.HasValue && (!double.IsFinite(_newParams.ConsumerDemandM3s.Value) || _newParams.ConsumerDemandM3s.Value < 0.0))
            return EditorCommandResult.Fail("INVALID_PARAM", "Consumer demand must be non-negative.");

        if (_newParams.ReservoirHeadM.HasValue && !double.IsFinite(_newParams.ReservoirHeadM.Value))
            return EditorCommandResult.Fail("INVALID_PARAM", "Reservoir head must be finite.");

        _oldParams = eq.Parameters with { };
        eq.Parameters = _newParams with { };
        project.BumpTopologyRevision();
        return EditorCommandResult.Ok($"Updated parameters on '{eq.DisplayName}'", _equipmentId, topologyChanged: true);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
        {
            eq.Parameters = _oldParams with { };
            project.BumpTopologyRevision();
        }
    }
}

public sealed class CreateConnectionCommand : IProjectEditCommand
{
    private readonly string _fromEqId;
    private readonly string _fromPortId;
    private readonly string _toEqId;
    private readonly string _toPortId;
    private readonly string _pipeCatalogId;
    private readonly double _rackElevationOffsetM;
    private readonly IReadOnlyList<Vec3D>? _manualWaypoints;
    private ProjectConnection? _created;

    public string Description => $"Connect {_fromEqId}:{_fromPortId} -> {_toEqId}:{_toPortId}";
    public bool AffectsTopology => true;

    public CreateConnectionCommand(
        string fromEqId,
        string fromPortId,
        string toEqId,
        string toPortId,
        string pipeCatalogId = "cat.pipe.steel_dn150",
        double rackElevationOffsetM = 0.0,
        IReadOnlyList<Vec3D>? manualWaypoints = null)
    {
        _fromEqId = fromEqId;
        _fromPortId = fromPortId;
        _toEqId = toEqId;
        _toPortId = toPortId;
        _pipeCatalogId = pipeCatalogId;
        _rackElevationOffsetM = rackElevationOffsetM;
        _manualWaypoints = manualWaypoints;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        PortCompatibilityResult compat = PortCompatibilityAndRouter.ValidateConnection(
            project, catalog, _fromEqId, _fromPortId, _toEqId, _toPortId, _pipeCatalogId);

        if (!compat.IsValid)
        {
            return EditorCommandResult.Fail(compat.ReasonCode, $"{compat.MessageEn} {compat.SuggestionEn}".Trim());
        }

        ProjectEquipment fromEq = project.TryGetEquipment(_fromEqId, out ProjectEquipment fe) ? fe : throw new InvalidOperationException();
        ProjectEquipment toEq = project.TryGetEquipment(_toEqId, out ProjectEquipment te) ? te : throw new InvalidOperationException();
        CatalogPortSpec fromPort = catalog.GetRequired(fromEq.CatalogId).Ports.First(p => p.PortId == _fromPortId);
        CatalogPortSpec toPort = catalog.GetRequired(toEq.CatalogId).Ports.First(p => p.PortId == _toPortId);

        int pipeDn = fromPort.NominalDiameterMm;
        double pipeId = fromPort.InnerDiameterM;
        double rough = 4.5e-5;
        double elbowK = PortCompatibilityAndRouter.Elbow90MinorLossK;
        string actualPipeCat = _pipeCatalogId;

        if (fromPort.NetworkType == PortNetworkType.Water)
        {
            if (!catalog.TryGetItem(_pipeCatalogId, out CatalogItemDefinition pipeCat) || pipeCat.PipeDefaults is null)
            {
                actualPipeCat = "cat.pipe.steel_dn150";
                pipeCat = catalog.GetRequired(actualPipeCat);
            }
            pipeDn = pipeCat.NominalDiameterMm;
            pipeId = pipeCat.PipeDefaults!.InnerDiameterM;
            rough = pipeCat.PipeDefaults.RoughnessM;
            elbowK = pipeCat.PipeDefaults.MinorLossPerElbowK;
        }
        else
        {
            actualPipeCat = fromPort.NetworkType == PortNetworkType.Power ? "cable.400v" : "signal.4_20ma";
            pipeDn = 0;
            pipeId = 0.0;
            rough = 0.0;
        }

        PipeRouteResult route = PortCompatibilityAndRouter.ComputeOrthogonalRoute(
            project, catalog, fromEq, fromPort, toEq, toPort, pipeDn, elbowK, _rackElevationOffsetM, _manualWaypoints);

        if (_created is null)
        {
            string connId = project.AllocateNextConnectionId();
            _created = new ProjectConnection(
                connId,
                fromEq.Id, _fromPortId,
                toEq.Id, _toPortId,
                fromPort.NetworkType,
                actualPipeCat,
                pipeDn, pipeId, rough,
                new List<Vec3D>(route.Waypoints),
                route.TotalLengthM,
                route.ElbowCount,
                route.ReducerCount,
                route.CalculatedMinorLossK,
                _manualWaypoints is not null && _manualWaypoints.Count > 0,
                _rackElevationOffsetM);
        }

        project.AddConnectionInternal(_created);
        string? warn = compat.RequiresReducer ? compat.MessageEn : route.WarningMessage;
        return EditorCommandResult.Ok($"Connected {_created.ConnectionId} (L={_created.CalculatedLengthM:F2} m, {_created.ElbowCount} elbows)", _created.ConnectionId, topologyChanged: true, warning: warn);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_created is not null)
        {
            project.RemoveConnectionInternal(_created.ConnectionId);
        }
    }
}

public sealed class RemoveConnectionCommand : IProjectEditCommand
{
    private readonly string _connectionId;
    private ProjectConnection? _removed;

    public string Description => $"Remove connection '{_connectionId}'";
    public bool AffectsTopology => true;

    public RemoveConnectionCommand(string connectionId)
    {
        _connectionId = connectionId;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetConnection(_connectionId, out ProjectConnection conn))
        {
            return EditorCommandResult.Fail("NOT_FOUND", $"Connection '{_connectionId}' not found.");
        }

        _removed = conn.DeepClone();
        project.RemoveConnectionInternal(_connectionId);
        return EditorCommandResult.Ok($"Removed connection '{_connectionId}'", _connectionId, topologyChanged: true);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_removed is not null)
        {
            project.AddConnectionInternal(_removed.DeepClone());
        }
    }
}

public sealed class UpdatePipeConnectionCommand : IProjectEditCommand
{
    private readonly string _connectionId;
    private readonly string _newPipeCatalogId;
    private readonly double _newRackOffsetM;
    private ProjectConnection? _backup;

    public string Description => $"Update pipe '{_connectionId}' to '{_newPipeCatalogId}'";
    public bool AffectsTopology => true;

    public UpdatePipeConnectionCommand(string connectionId, string newPipeCatalogId, double newRackOffsetM = 0.0)
    {
        _connectionId = connectionId;
        _newPipeCatalogId = newPipeCatalogId;
        _newRackOffsetM = newRackOffsetM;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetConnection(_connectionId, out ProjectConnection conn))
            return EditorCommandResult.Fail("NOT_FOUND", $"Connection '{_connectionId}' not found.");
        if (conn.NetworkType != PortNetworkType.Water)
            return EditorCommandResult.Fail("NOT_PIPE", "Only hydraulic water connections accept pipe catalog specs.");
        if (!catalog.TryGetItem(_newPipeCatalogId, out CatalogItemDefinition pipeCat) || pipeCat.PipeDefaults is null)
            return EditorCommandResult.Fail("INVALID_PIPE", $"Pipe catalog '{_newPipeCatalogId}' not found.");

        _backup = conn.DeepClone();
        conn.PipeCatalogId = _newPipeCatalogId;
        conn.NominalDiameterMm = pipeCat.NominalDiameterMm;
        conn.InnerDiameterM = pipeCat.PipeDefaults.InnerDiameterM;
        conn.RoughnessM = pipeCat.PipeDefaults.RoughnessM;
        conn.PipeRackElevationOffsetM = Math.Clamp(_newRackOffsetM, 0.0, 12.0);
        MoveOrRotateEquipmentCommand.RecomputeRouteInPlace(project, catalog, conn);
        project.BumpTopologyRevision();
        return EditorCommandResult.Ok($"Updated pipe '{_connectionId}' to DN{conn.NominalDiameterMm} (L={conn.CalculatedLengthM:F2} m)", _connectionId, topologyChanged: true);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_backup is null || !project.TryGetConnection(_connectionId, out ProjectConnection conn)) return;
        conn.PipeCatalogId = _backup.PipeCatalogId;
        conn.NominalDiameterMm = _backup.NominalDiameterMm;
        conn.InnerDiameterM = _backup.InnerDiameterM;
        conn.RoughnessM = _backup.RoughnessM;
        conn.PipeRackElevationOffsetM = _backup.PipeRackElevationOffsetM;
        conn.RouteWaypoints = new List<Vec3D>(_backup.RouteWaypoints);
        conn.CalculatedLengthM = _backup.CalculatedLengthM;
        conn.ElbowCount = _backup.ElbowCount;
        conn.ReducerCount = _backup.ReducerCount;
        conn.CalculatedMinorLossK = _backup.CalculatedMinorLossK;
        project.BumpTopologyRevision();
    }
}

public sealed class DuplicateEquipmentCommand : IProjectEditCommand
{
    private readonly string _sourceEquipmentId;
    private readonly Vec3D _offset;
    private ProjectEquipment? _created;

    public string Description => $"Duplicate '{_sourceEquipmentId}'";
    public bool AffectsTopology => true;

    public DuplicateEquipmentCommand(string sourceEquipmentId, Vec3D offset)
    {
        _sourceEquipmentId = sourceEquipmentId;
        _offset = offset;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetEquipment(_sourceEquipmentId, out ProjectEquipment src))
        {
            return EditorCommandResult.Fail("NOT_FOUND", $"Source equipment '{_sourceEquipmentId}' not found.");
        }

        if (_created is null)
        {
            CatalogItemDefinition cat = catalog.GetRequired(src.CatalogId);
            string newId = project.AllocateNextEquipmentId(cat.PhysicalRole.ToString().ToLowerInvariant());
            SpatialTransform xform = new(src.Transform.Position + _offset, src.Transform.RotationDeg, src.Transform.Scale);
            _created = new ProjectEquipment(new StableId(newId), src.CatalogId, src.FacilityId, $"{src.DisplayName} (Copy)", xform, src.Parameters with { });
        }

        project.AddEquipmentInternal(_created);
        return EditorCommandResult.Ok($"Duplicated to '{_created.DisplayName}'", _created.Id.Value, topologyChanged: true);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_created is not null) project.RemoveEquipmentInternal(_created.Id.Value);
    }
}

public sealed class AddFacilityCommand : IProjectEditCommand
{
    private readonly string _name;
    private readonly Vec3D _origin;
    private FacilityUnit? _created;

    public string Description => $"Add facility '{_name}'";
    public bool AffectsTopology => true;

    public AddFacilityCommand(string name, Vec3D origin)
    {
        _name = name;
        _origin = origin;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (string.IsNullOrWhiteSpace(_name)) return EditorCommandResult.Fail("INVALID_NAME", "Facility name required.");
        _created ??= new FacilityUnit(project.AllocateNextFacilityId(), _name.Trim(), _origin);
        project.AddFacilityInternal(_created);
        return EditorCommandResult.Ok($"Added facility '{_created.FacilityId}'", _created.FacilityId, topologyChanged: true);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (_created is not null) project.RemoveFacilityInternal(_created.FacilityId);
    }
}

/// <summary>
/// Updates ONLY the 2D Process Flowsheet presentation coordinate of an equipment.
/// Strictly guaranteed never to mutate 3D Transform or hydraulic topology!
/// </summary>
public sealed class UpdateFlowsheetPositionCommand : IProjectEditCommand
{
    private readonly string _equipmentId;
    private readonly Vec2D _newPos2D;
    private Vec2D? _oldPos2D;

    public string Description => $"Move 2D flowsheet symbol '{_equipmentId}'";
    public bool AffectsTopology => false;

    public UpdateFlowsheetPositionCommand(string equipmentId, Vec2D newPos2D)
    {
        _equipmentId = equipmentId;
        _newPos2D = newPos2D;
    }

    public EditorCommandResult Execute(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (!project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
            return EditorCommandResult.Fail("NOT_FOUND", $"Equipment '{_equipmentId}' not found.");
        if (!double.IsFinite(_newPos2D.X) || !double.IsFinite(_newPos2D.Y))
            return EditorCommandResult.Fail("INVALID_POS", "Flowsheet position must be finite.");

        _oldPos2D = eq.FlowsheetPosition2D is not null ? eq.FlowsheetPosition2D with { } : null;
        eq.FlowsheetPosition2D = _newPos2D with { };
        project.BumpVisualOnlyRevision();
        return EditorCommandResult.Ok("Moved 2D symbol (3D layout unchanged)", _equipmentId, topologyChanged: false);
    }

    public void Undo(IndustrialProject project, IndustrialCatalog catalog)
    {
        if (project.TryGetEquipment(_equipmentId, out ProjectEquipment eq))
        {
            eq.FlowsheetPosition2D = _oldPos2D is not null ? _oldPos2D with { } : null;
            project.BumpVisualOnlyRevision();
        }
    }
}
