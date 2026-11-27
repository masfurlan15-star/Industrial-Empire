using System.Text.Json;
using System.Text.Json.Serialization;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Core.Engineering;

public enum PhysicalEquipmentRole
{
    StructuralOnly = 0,
    Tank = 1,
    Pump = 2,
    Valve = 3,
    Pipe = 4,
    Fitting = 5,
    Junction = 6,
    Instrument = 7,
    Reservoir = 8,
    Consumer = 9,
    PowerSource = 10,
    Controller = 11
}

public enum PortConnectionDirection
{
    Inlet = 0,
    Outlet = 1,
    Bidirectional = 2,
    Signal = 3
}

public enum PortNetworkType
{
    Water = 0,
    Power = 1,
    Signal = 2
}

public sealed record CatalogPortSpec(
    string PortId,
    string ConnectionKind,
    PortConnectionDirection Direction,
    int NominalDiameterMm,
    double InnerDiameterM,
    PortNetworkType NetworkType,
    double[] LocalOffset,
    double[] LocalDirection)
{
    public Vec3D LocalOffsetVec => LocalOffset.Length >= 3 ? new Vec3D(LocalOffset[0], LocalOffset[1], LocalOffset[2]) : Vec3D.Zero;
    public Vec3D LocalDirectionVec => LocalDirection.Length >= 3 ? new Vec3D(LocalDirection[0], LocalDirection[1], LocalDirection[2]) : new Vec3D(1, 0, 0);
}

public sealed record CatalogTankDefaults(double CrossSectionAreaM2, double MaxHeightM, double InitialVolumeM3, bool AllowOverflow = true);

public sealed record CatalogPumpDefaults(
    double ShutoffHeadM,
    double RatedFlowM3s,
    double RatedHeadM,
    double RatedSpeedRpm,
    double BestEfficiencyFraction,
    double RatedElectricalPowerW,
    double ShutoffPowerFraction = 0.35,
    double CurveExponent = 2.0);

public sealed record CatalogValveDefaults(
    double InnerDiameterM,
    ValveKind Kind,
    double FullyOpenLossK,
    double RangeabilityR = 25.0,
    double InitialOpening = 1.0);

public sealed record CatalogPipeDefaults(double InnerDiameterM, double RoughnessM, double MinorLossPerElbowK = 0.45);
public sealed record CatalogInstrumentDefaults(InstrumentMeasurementKind Kind, string EngineeringUnit);
public sealed record CatalogReservoirDefaults(double InitialHeadM, bool IsExternalSupply = true);
public sealed record CatalogConsumerDefaults(double InitialRequestedDemandM3s, double MinPressurePa = 0.0, double RequiredPressurePa = 120_000.0, double PressureExponent = 0.5);
public sealed record CatalogControllerDefaults(
    string ModelCode,
    int DigitalInputCapacity,
    int DigitalOutputCapacity,
    int AnalogInputCapacity,
    int AnalogOutputCapacity,
    double DefaultScanHz,
    double MaxScanHz,
    int MaxBlocks,
    int MaxVariables,
    IReadOnlyList<string> DefaultModules)
{
    public VirtualPlcHardwareSpec ToHardwareSpec() => new(
        ModelCode, DigitalInputCapacity, DigitalOutputCapacity, AnalogInputCapacity, AnalogOutputCapacity,
        DefaultScanHz, MaxScanHz, MaxBlocks, MaxVariables, DefaultModules);
}

public sealed record CatalogItemDefinition(
    string CatalogId,
    string Family,
    string FictionalManufacturer,
    string CommercialModel,
    string DisplayNamePt,
    string DisplayNameEn,
    double[] DimensionsMeters,
    double BoundingRadiusMeters,
    double[] BoundsCenterOffset,
    int NominalDiameterMm,
    double InnerDiameterM,
    bool IsPhysicallySimulated,
    PhysicalEquipmentRole PhysicalRole,
    string AirAssetKey,
    double[] VisualScale,
    decimal FictionalPriceCredits,
    int LeadTimeDays,
    string DataRevision,
    string Provenance,
    string SolverInfluencePt,
    string SolverInfluenceEn,
    IReadOnlyList<CatalogPortSpec> Ports,
    CatalogTankDefaults? TankDefaults = null,
    CatalogPumpDefaults? PumpDefaults = null,
    CatalogValveDefaults? ValveDefaults = null,
    CatalogPipeDefaults? PipeDefaults = null,
    CatalogInstrumentDefaults? InstrumentDefaults = null,
    CatalogReservoirDefaults? ReservoirDefaults = null,
    CatalogConsumerDefaults? ConsumerDefaults = null,
    CatalogControllerDefaults? ControllerDefaults = null)
{
    public Vec3D BoundsCenterVec => BoundsCenterOffset.Length >= 3 ? new Vec3D(BoundsCenterOffset[0], BoundsCenterOffset[1], BoundsCenterOffset[2]) : Vec3D.Zero;
    public Vec3D VisualScaleVec => VisualScale.Length >= 3 ? new Vec3D(VisualScale[0], VisualScale[1], VisualScale[2]) : Vec3D.One;
    public string DimensionsLabel => DimensionsMeters.Length >= 3
        ? $"{DimensionsMeters[0]:F2} × {DimensionsMeters[1]:F2} × {DimensionsMeters[2]:F2} m"
        : "1.00 × 1.00 × 1.00 m";

    public bool TryGetPort(string portId, out CatalogPortSpec port)
    {
        for (int i = 0; i < Ports.Count; i++)
        {
            if (string.Equals(Ports[i].PortId, portId, StringComparison.Ordinal))
            {
                port = Ports[i];
                return true;
            }
        }
        port = default!;
        return false;
    }

    public EquipmentCatalogDefinition ToEquipmentCatalogDefinition()
    {
        IReadOnlyList<ConnectionPortDefinition> ports = Ports
            .Select(p => new ConnectionPortDefinition(
                p.PortId,
                p.NetworkType.ToString().ToLowerInvariant(),
                p.NominalDiameterMm > 0 ? $"DN{p.NominalDiameterMm}" : p.ConnectionKind,
                p.LocalOffsetVec,
                p.LocalDirectionVec))
            .ToList();

        Dictionary<EquipmentVisualLod, string> lodPaths = new()
        {
            [EquipmentVisualLod.Lod0Technical] = $"res://assets/models/pilot_station/technical/{AirAssetKey}.glb",
            [EquipmentVisualLod.Lod1Diorama] = $"res://assets/models/pilot_station/diorama/{AirAssetKey}.glb",
            [EquipmentVisualLod.Lod2Simplified] = $"res://assets/models/pilot_station/lod2/{AirAssetKey}.glb",
            [EquipmentVisualLod.Lod3Aggregate] = $"res://assets/models/pilot_station/lod3/{AirAssetKey}.glb"
        };

        return new EquipmentCatalogDefinition(
            new StableId(CatalogId),
            AirAssetKey,
            Family,
            DimensionsLabel,
            BoundingRadiusMeters,
            BoundsCenterVec,
            ports,
            lodPaths);
    }
}

public sealed record CatalogDocument(
    string SchemaVersion,
    string CatalogRevision,
    string Disclaimer,
    IReadOnlyList<CatalogItemDefinition> Items);

public sealed record CatalogValidationResult(bool IsValid, IReadOnlyList<string> Errors);

/// <summary>
/// Data-driven, schema-validated industrial equipment catalog shared across Core, Application, SimulationLab, and Godot.
/// </summary>
public sealed class IndustrialCatalog
{
    public const string ExpectedSchemaVersion = "0.4.0-m3-catalog";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly Dictionary<string, CatalogItemDefinition> _byId = new(StringComparer.Ordinal);
    private readonly List<CatalogItemDefinition> _items = [];

    public string SchemaVersion { get; }
    public string CatalogRevision { get; }
    public string Disclaimer { get; }
    public IReadOnlyList<CatalogItemDefinition> Items => _items;
    public IReadOnlyList<string> Families { get; }

    public IndustrialCatalog(CatalogDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        SchemaVersion = doc.SchemaVersion;
        CatalogRevision = doc.CatalogRevision;
        Disclaimer = doc.Disclaimer;
        _items.AddRange(doc.Items);

        foreach (CatalogItemDefinition item in _items)
        {
            _byId[item.CatalogId] = item;
        }

        Families = _items.Select(i => i.Family).Distinct(StringComparer.Ordinal).OrderBy(f => f, StringComparer.Ordinal).ToList();
    }

    public bool TryGetItem(string catalogId, out CatalogItemDefinition item) =>
        _byId.TryGetValue(catalogId, out item!);

    public CatalogItemDefinition GetRequired(string catalogId) =>
        _byId.TryGetValue(catalogId, out CatalogItemDefinition? item)
            ? item
            : throw new KeyNotFoundException($"Catalog item '{catalogId}' not found.");

    public IReadOnlyList<CatalogItemDefinition> GetPlaceableItems() =>
        _items.Where(i => i.PhysicalRole != PhysicalEquipmentRole.Pipe && i.PhysicalRole != PhysicalEquipmentRole.Fitting).ToList();

    public IReadOnlyList<CatalogItemDefinition> GetPipeCatalogItems() =>
        _items.Where(i => i.PhysicalRole == PhysicalEquipmentRole.Pipe).ToList();

    public IReadOnlyList<CatalogItemDefinition> Search(string? query, string? familyFilter = null, bool placeableOnly = false)
    {
        IEnumerable<CatalogItemDefinition> seq = placeableOnly ? GetPlaceableItems() : _items;
        if (!string.IsNullOrWhiteSpace(familyFilter) && !string.Equals(familyFilter, "All", StringComparison.OrdinalIgnoreCase))
        {
            seq = seq.Where(i => string.Equals(i.Family, familyFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            string q = query.Trim();
            seq = seq.Where(i =>
                i.CatalogId.Contains(q, StringComparison.OrdinalIgnoreCase)
                || i.CommercialModel.Contains(q, StringComparison.OrdinalIgnoreCase)
                || i.DisplayNamePt.Contains(q, StringComparison.OrdinalIgnoreCase)
                || i.DisplayNameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                || i.FictionalManufacturer.Contains(q, StringComparison.OrdinalIgnoreCase)
                || i.Family.Contains(q, StringComparison.OrdinalIgnoreCase));
        }

        return seq.ToList();
    }

    public static IndustrialCatalog LoadFromJsonFile(string filePath)
    {
        string json = File.ReadAllText(filePath);
        return LoadFromJson(json);
    }

    public static IndustrialCatalog LoadFromJson(string json)
    {
        CatalogDocument? doc = JsonSerializer.Deserialize<CatalogDocument>(json, JsonOptions);
        if (doc is null)
        {
            throw new InvalidDataException("Catalog JSON deserialized to null.");
        }

        IndustrialCatalog catalog = new(doc);
        CatalogValidationResult val = catalog.Validate();
        if (!val.IsValid)
        {
            throw new InvalidDataException($"Industrial catalog validation failed: {string.Join("; ", val.Errors)}");
        }

        return catalog;
    }

    public static string LocateDefaultCatalogPath(string? startDirectory = null)
    {
        string start = startDirectory ?? AppContext.BaseDirectory;
        DirectoryInfo? dir = new(Path.GetFullPath(start));
        while (dir is not null)
        {
            string candidate = Path.Combine(dir.FullName, "content", "equipment", "industrial_catalog_v1.json");
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }

        string cwdCandidate = Path.Combine(Directory.GetCurrentDirectory(), "content", "equipment", "industrial_catalog_v1.json");
        if (File.Exists(cwdCandidate)) return cwdCandidate;

        throw new FileNotFoundException("Could not locate 'content/equipment/industrial_catalog_v1.json' in workspace hierarchy.");
    }

    public static IndustrialCatalog LoadDefault(string? startDirectory = null) =>
        LoadFromJsonFile(LocateDefaultCatalogPath(startDirectory));

    public CatalogValidationResult Validate()
    {
        List<string> errors = [];
        if (!string.Equals(SchemaVersion, ExpectedSchemaVersion, StringComparison.Ordinal))
        {
            errors.Add($"Invalid catalog schemaVersion '{SchemaVersion}'; expected '{ExpectedSchemaVersion}'.");
        }
        if (string.IsNullOrWhiteSpace(Disclaimer))
        {
            errors.Add("Catalog must include an explicit fictional/non-certified disclaimer.");
        }
        if (_items.Count == 0)
        {
            errors.Add("Catalog contains zero items.");
        }

        HashSet<string> ids = new(StringComparer.Ordinal);
        foreach (CatalogItemDefinition item in _items)
        {
            if (string.IsNullOrWhiteSpace(item.CatalogId) || !ids.Add(item.CatalogId))
            {
                errors.Add($"Duplicate or empty catalogId '{item.CatalogId}'.");
            }
            if (string.IsNullOrWhiteSpace(item.FictionalManufacturer) || string.IsNullOrWhiteSpace(item.CommercialModel))
            {
                errors.Add($"Catalog item '{item.CatalogId}' missing manufacturer or commercial model.");
            }
            if (string.IsNullOrWhiteSpace(item.AirAssetKey))
            {
                errors.Add($"Catalog item '{item.CatalogId}' missing AirAssetKey.");
            }
            if (item.BoundingRadiusMeters <= 0 || !double.IsFinite(item.BoundingRadiusMeters))
            {
                errors.Add($"Catalog item '{item.CatalogId}' has invalid BoundingRadiusMeters.");
            }
            if (item.FictionalPriceCredits < 0 || item.LeadTimeDays < 0)
            {
                errors.Add($"Catalog item '{item.CatalogId}' has negative reference price or lead time.");
            }

            if (item.PhysicalRole == PhysicalEquipmentRole.Tank)
            {
                if (item.TankDefaults is null) errors.Add($"Tank '{item.CatalogId}' missing tankDefaults.");
                else try { new TankSpec(item.TankDefaults.CrossSectionAreaM2, item.TankDefaults.MaxHeightM, item.TankDefaults.InitialVolumeM3, item.TankDefaults.AllowOverflow).Validate(); } catch (Exception ex) { errors.Add($"{item.CatalogId}: {ex.Message}"); }
            }
            else if (item.PhysicalRole == PhysicalEquipmentRole.Pump)
            {
                if (item.PumpDefaults is null) errors.Add($"Pump '{item.CatalogId}' missing pumpDefaults.");
                else try { new PumpCurveSpec(item.PumpDefaults.ShutoffHeadM, item.PumpDefaults.RatedFlowM3s, item.PumpDefaults.RatedHeadM, item.PumpDefaults.RatedSpeedRpm, item.PumpDefaults.BestEfficiencyFraction, item.PumpDefaults.RatedElectricalPowerW, item.PumpDefaults.ShutoffPowerFraction, item.PumpDefaults.CurveExponent).Validate(); } catch (Exception ex) { errors.Add($"{item.CatalogId}: {ex.Message}"); }
            }
            else if (item.PhysicalRole == PhysicalEquipmentRole.Valve)
            {
                if (item.ValveDefaults is null) errors.Add($"Valve '{item.CatalogId}' missing valveDefaults.");
                else try { new ValveSpec(item.ValveDefaults.InnerDiameterM, item.ValveDefaults.Kind, item.ValveDefaults.FullyOpenLossK, item.ValveDefaults.RangeabilityR, item.ValveDefaults.InitialOpening).Validate(); } catch (Exception ex) { errors.Add($"{item.CatalogId}: {ex.Message}"); }
            }
            else if (item.PhysicalRole == PhysicalEquipmentRole.Pipe)
            {
                if (item.PipeDefaults is null || item.PipeDefaults.InnerDiameterM <= 0) errors.Add($"Pipe '{item.CatalogId}' missing valid pipeDefaults.");
            }
            else if (item.PhysicalRole == PhysicalEquipmentRole.Controller)
            {
                if (item.ControllerDefaults is null || item.ControllerDefaults.MaxBlocks <= 0 || item.ControllerDefaults.DefaultScanHz <= 0)
                    errors.Add($"Controller '{item.CatalogId}' missing valid controllerDefaults.");
            }

            HashSet<string> portIds = new(StringComparer.Ordinal);
            foreach (CatalogPortSpec p in item.Ports)
            {
                if (string.IsNullOrWhiteSpace(p.PortId) || !portIds.Add(p.PortId))
                {
                    errors.Add($"Item '{item.CatalogId}' has duplicate or empty portId '{p.PortId}'.");
                }
            }
        }

        return new CatalogValidationResult(errors.Count == 0, errors);
    }
}
