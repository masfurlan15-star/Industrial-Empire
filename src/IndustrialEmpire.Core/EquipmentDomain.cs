namespace IndustrialEmpire.Core;

public readonly record struct Vec3D(double X, double Y, double Z)
{
    public static Vec3D Zero => new(0.0, 0.0, 0.0);
    public static Vec3D One => new(1.0, 1.0, 1.0);

    public static Vec3D operator +(Vec3D a, Vec3D b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3D operator -(Vec3D a, Vec3D b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);

    public double DistanceTo(Vec3D other)
    {
        double dx = X - other.X;
        double dy = Y - other.Y;
        double dz = Z - other.Z;
        return Math.Sqrt(dx * dx + dy * dy + dz * dz);
    }
}

public readonly record struct SpatialTransform
{
    public Vec3D Position { get; init; }
    public Vec3D RotationDeg { get; init; }
    public Vec3D Scale { get; init; }

    [System.Text.Json.Serialization.JsonConstructor]
    public SpatialTransform(Vec3D position, Vec3D rotationDeg, Vec3D scale)
    {
        Position = position;
        RotationDeg = rotationDeg;
        Scale = scale;
    }

    public SpatialTransform(Vec3D position) : this(position, Vec3D.Zero, Vec3D.One) { }
    public SpatialTransform(Vec3D position, Vec3D rotationDeg) : this(position, rotationDeg, Vec3D.One) { }

    public static SpatialTransform FromPosition(double x, double y, double z, double yawDeg = 0.0) =>
        new(new Vec3D(x, y, z), new Vec3D(0.0, yawDeg, 0.0), Vec3D.One);

    /// <summary>
    /// Transforms a local metric offset (Y-up) into world space using Y-axis yaw rotation and scale.
    /// Guarantees connection ports stay invariant across visual LOD representations.
    /// </summary>
    public Vec3D TransformLocalPoint(Vec3D local)
    {
        double sx = local.X * Scale.X;
        double sy = local.Y * Scale.Y;
        double sz = local.Z * Scale.Z;

        double rad = RotationDeg.Y * (Math.PI / 180.0);
        double cos = Math.Cos(rad);
        double sin = Math.Sin(rad);

        // Godot right-handed Y-up rotation around +Y: x' = x*cos + z*sin, z' = -x*sin + z*cos
        double rx = sx * cos + sz * sin;
        double rz = -sx * sin + sz * cos;
        return new Vec3D(Position.X + rx, Position.Y + sy, Position.Z + rz);
    }
}

public enum EquipmentOperationalState
{
    Standby = 0,
    Running = 1,
    Faulted = 2,
    Maintenance = 3
}

/// <summary>
/// Visual-only Level of Detail tiers for Adaptive Industrial Realism (AIR).
/// Distinct from future physical simulation fidelity layers (L0-L3 in TECHNICAL_ARCHITECTURE.md).
/// </summary>
public enum EquipmentVisualLod
{
    Lod0Technical = 0,
    Lod1Diorama = 1,
    Lod2Simplified = 2,
    Lod3Aggregate = 3
}

public sealed record ConnectionPortDefinition(
    string PortId,
    string Medium,
    string NominalSpec,
    Vec3D LocalOffset,
    Vec3D LocalDirection);

public sealed record EquipmentCatalogDefinition(
    StableId CatalogId,
    string AssetKey,
    string Family,
    string DimensionsLabel,
    double BoundingRadiusMeters,
    Vec3D BoundsCenterOffset,
    IReadOnlyList<ConnectionPortDefinition> Ports,
    IReadOnlyDictionary<EquipmentVisualLod, string> VisualProfilePaths);

public sealed record EquipmentConnection(
    string ConnectionId,
    StableId FromEquipmentId,
    string FromPortId,
    StableId ToEquipmentId,
    string ToPortId,
    string Medium);

/// <summary>
/// Persistent equipment entity strictly decoupled from its visual representation (LOD / Mesh / MultiMesh).
/// Switching LOD never mutates Id, CatalogId, Transform, Ports, or OperationalState.
/// </summary>
public sealed class EquipmentEntity
{
    public StableId Id { get; }
    public EquipmentCatalogDefinition Catalog { get; }
    public string SectorId { get; }
    public string ProcessUnitId { get; }
    public string DisplayName { get; }
    public SpatialTransform Transform { get; }
    public EquipmentOperationalState OperationalState { get; private set; }
    public double DemonstrativeLoadFactor { get; private set; }
    public long StateRevision { get; private set; }

    public EquipmentEntity(
        StableId id,
        EquipmentCatalogDefinition catalog,
        string sectorId,
        string processUnitId,
        string displayName,
        SpatialTransform transform,
        EquipmentOperationalState initialState = EquipmentOperationalState.Running,
        double initialLoadFactor = 0.75)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        if (string.IsNullOrWhiteSpace(sectorId)) throw new ArgumentException("SectorId required.", nameof(sectorId));
        if (string.IsNullOrWhiteSpace(processUnitId)) throw new ArgumentException("ProcessUnitId required.", nameof(processUnitId));
        if (string.IsNullOrWhiteSpace(displayName)) throw new ArgumentException("DisplayName required.", nameof(displayName));

        Id = id;
        Catalog = catalog;
        SectorId = sectorId.Trim();
        ProcessUnitId = processUnitId.Trim();
        DisplayName = displayName.Trim();
        Transform = transform;
        OperationalState = initialState;
        DemonstrativeLoadFactor = Math.Clamp(initialLoadFactor, 0.0, 1.0);
        StateRevision = 1;
    }

    public void SetOperationalState(EquipmentOperationalState state, double loadFactor)
    {
        double clamped = Math.Clamp(loadFactor, 0.0, 1.0);
        if (OperationalState == state && Math.Abs(DemonstrativeLoadFactor - clamped) < 1e-6)
        {
            return;
        }

        OperationalState = state;
        DemonstrativeLoadFactor = clamped;
        StateRevision++;
    }

    public Vec3D GetWorldBoundsCenter() => Transform.TransformLocalPoint(Catalog.BoundsCenterOffset);

    public Vec3D GetWorldPortPosition(string portId)
    {
        for (int i = 0; i < Catalog.Ports.Count; i++)
        {
            if (string.Equals(Catalog.Ports[i].PortId, portId, StringComparison.Ordinal))
            {
                return Transform.TransformLocalPoint(Catalog.Ports[i].LocalOffset);
            }
        }

        throw new KeyNotFoundException($"Port '{portId}' not found on catalog '{Catalog.CatalogId.Value}'.");
    }
}

public sealed record LodEvaluationConfig(
    double Lod0MaxDistance = 18.0,
    double Lod1MaxDistance = 54.0,
    double Lod2MaxDistance = 112.0,
    double Lod0MinScreenPx = 110.0,
    double Lod1MinScreenPx = 34.0,
    double Lod2MinScreenPx = 12.0,
    double HysteresisMargin = 0.15,
    double SelectionBoostMaxDistance = 65.0);

/// <summary>
/// Pure .NET Adaptive Industrial Realism (AIR) LOD evaluator with screen-size projection,
/// distance thresholds, quality bias decoupling, hysteresis anti-flicker band, and selection boost.
/// </summary>
public static class AdaptiveLodEvaluator
{
    public static double ComputeProjectedDiameterPx(
        double boundingRadiusMeters,
        double distanceMeters,
        double verticalFovDeg,
        double viewportHeightPx)
    {
        double safeDist = Math.Max(0.25, distanceMeters);
        double halfFovRad = Math.Clamp(verticalFovDeg, 10.0, 120.0) * 0.5 * (Math.PI / 180.0);
        double visibleHeightAtDist = 2.0 * safeDist * Math.Tan(halfFovRad);
        return (2.0 * boundingRadiusMeters / visibleHeightAtDist) * viewportHeightPx;
    }

    public static EquipmentVisualLod Evaluate(
        double distanceMeters,
        double boundingRadiusMeters,
        double verticalFovDeg,
        double viewportHeightPx,
        EquipmentVisualLod currentLod,
        bool isSelected,
        double qualityLodBias,
        LodEvaluationConfig? config = null)
    {
        LodEvaluationConfig cfg = config ?? new LodEvaluationConfig();
        double bias = Math.Clamp(qualityLodBias, 0.5, 1.8);

        if (isSelected)
        {
            return distanceMeters <= cfg.SelectionBoostMaxDistance
                ? EquipmentVisualLod.Lod0Technical
                : EquipmentVisualLod.Lod1Diorama;
        }

        double screenPx = ComputeProjectedDiameterPx(boundingRadiusMeters, distanceMeters, verticalFovDeg, viewportHeightPx);
        double h = Math.Clamp(cfg.HysteresisMargin, 0.0, 0.35);

        // Apply quality bias to distance ceilings (higher quality keeps LOD0/LOD1 further out).
        double d0 = cfg.Lod0MaxDistance * bias;
        double d1 = cfg.Lod1MaxDistance * bias;
        double d2 = cfg.Lod2MaxDistance * bias;

        double p0 = cfg.Lod0MinScreenPx / bias;
        double p1 = cfg.Lod1MinScreenPx / bias;
        double p2 = cfg.Lod2MinScreenPx / bias;

        // Hysteresis: upgrading to finer LOD requires crossing stricter threshold (-h distance / +h pixels);
        // downgrading to coarser LOD requires crossing looser threshold (+h distance / -h pixels).
        return currentLod switch
        {
            EquipmentVisualLod.Lod0Technical =>
                (distanceMeters > d0 * (1.0 + h) || screenPx < p0 * (1.0 - h))
                    ? EvaluateCoarser(distanceMeters, screenPx, d1, d2, p1, p2)
                    : EquipmentVisualLod.Lod0Technical,

            EquipmentVisualLod.Lod1Diorama =>
                (distanceMeters < d0 * (1.0 - h) && screenPx > p0 * (1.0 + h))
                    ? EquipmentVisualLod.Lod0Technical
                    : (distanceMeters > d1 * (1.0 + h) || screenPx < p1 * (1.0 - h))
                        ? (distanceMeters > d2 * (1.0 + h) || screenPx < p2 * (1.0 - h)
                            ? EquipmentVisualLod.Lod3Aggregate
                            : EquipmentVisualLod.Lod2Simplified)
                        : EquipmentVisualLod.Lod1Diorama,

            EquipmentVisualLod.Lod2Simplified =>
                (distanceMeters < d0 * (1.0 - h) && screenPx > p0 * (1.0 + h))
                    ? EquipmentVisualLod.Lod0Technical
                    : (distanceMeters < d1 * (1.0 - h) && screenPx > p1 * (1.0 + h))
                        ? EquipmentVisualLod.Lod1Diorama
                        : (distanceMeters > d2 * (1.0 + h) || screenPx < p2 * (1.0 - h))
                            ? EquipmentVisualLod.Lod3Aggregate
                            : EquipmentVisualLod.Lod2Simplified,

            _ => // Lod3Aggregate
                (distanceMeters < d0 * (1.0 - h) && screenPx > p0 * (1.0 + h))
                    ? EquipmentVisualLod.Lod0Technical
                    : (distanceMeters < d1 * (1.0 - h) && screenPx > p1 * (1.0 + h))
                        ? EquipmentVisualLod.Lod1Diorama
                        : (distanceMeters < d2 * (1.0 - h) && screenPx > p2 * (1.0 + h))
                            ? EquipmentVisualLod.Lod2Simplified
                            : EquipmentVisualLod.Lod3Aggregate
        };
    }

    private static EquipmentVisualLod EvaluateCoarser(
        double dist,
        double px,
        double d1,
        double d2,
        double p1,
        double p2)
    {
        if (dist <= d1 && px >= p1) return EquipmentVisualLod.Lod1Diorama;
        if (dist <= d2 && px >= p2) return EquipmentVisualLod.Lod2Simplified;
        return EquipmentVisualLod.Lod3Aggregate;
    }
}
