using IndustrialEmpire.Core;
using Xunit;

namespace IndustrialEmpire.Core.Tests;

public sealed class HybridLodDomainTests
{
    private static EquipmentCatalogDefinition SamplePumpCatalog() => new(
        new StableId("cat.test.pump"),
        "pump_centrifugal_skid",
        "Rotating Equipment",
        "2.06 x 0.86 x 1.08 m",
        1.25,
        new Vec3D(0.05, 0.55, 0.0),
        [
            new ConnectionPortDefinition("suction", "water", "DN150", new Vec3D(-0.85, 0.65, 0.0), new Vec3D(-1, 0, 0)),
            new ConnectionPortDefinition("discharge", "water", "DN150", new Vec3D(-0.42, 1.08, 0.0), new Vec3D(0, 1, 0)),
        ],
        new Dictionary<EquipmentVisualLod, string>
        {
            [EquipmentVisualLod.Lod0Technical] = "technical/pump.glb",
            [EquipmentVisualLod.Lod1Diorama] = "diorama/pump.glb",
            [EquipmentVisualLod.Lod2Simplified] = "lod2/pump.glb",
            [EquipmentVisualLod.Lod3Aggregate] = "lod3/pump.glb",
        });

    [Fact]
    public void LodEvaluation_DoesNotAlterEquipmentIdentityStateOrPorts()
    {
        EquipmentEntity eq = new(
            new StableId("u001.pump.p01"),
            SamplePumpCatalog(),
            "SEC-01",
            "U-001",
            "Pump P-01",
            SpatialTransform.FromPosition(10.0, 0.25, -4.0, yawDeg: 90.0),
            EquipmentOperationalState.Running,
            0.82);

        Vec3D portBefore = eq.GetWorldPortPosition("suction");
        long revBefore = eq.StateRevision;

        EquipmentVisualLod lod = EquipmentVisualLod.Lod0Technical;
        foreach (double dist in new[] { 6.0, 28.0, 70.0, 140.0, 8.0 })
        {
            lod = AdaptiveLodEvaluator.Evaluate(dist, eq.Catalog.BoundingRadiusMeters, 36.0, 900.0, lod, isSelected: false, qualityLodBias: 1.0);
        }

        Assert.Equal("u001.pump.p01", eq.Id.Value);
        Assert.Equal(EquipmentOperationalState.Running, eq.OperationalState);
        Assert.Equal(revBefore, eq.StateRevision);
        Assert.Equal(portBefore, eq.GetWorldPortPosition("suction"));
        Assert.Equal(EquipmentVisualLod.Lod0Technical, lod);
    }

    [Fact]
    public void LodHysteresis_PreventsOscillationNearBoundary()
    {
        LodEvaluationConfig cfg = new(Lod0MaxDistance: 16.0, Lod0MinScreenPx: 115.0, HysteresisMargin: 0.15);

        // Start at LOD 0 and move just past nominal 16m (17.0m is within +15% hysteresis band -> stays LOD 0)
        EquipmentVisualLod lod = AdaptiveLodEvaluator.Evaluate(17.0, 1.8, 36.0, 900.0, EquipmentVisualLod.Lod0Technical, false, 1.0, cfg);
        Assert.Equal(EquipmentVisualLod.Lod0Technical, lod);

        // Move well past hysteresis band (24m) -> downgrades cleanly to LOD 1
        lod = AdaptiveLodEvaluator.Evaluate(24.0, 1.8, 36.0, 900.0, lod, false, 1.0, cfg);
        Assert.Equal(EquipmentVisualLod.Lod1Diorama, lod);

        // Move slightly inside nominal 16m (15.0m is still inside -15% hysteresis band [13.6m..18.4m]) -> stays LOD 1 (no ping-pong!)
        lod = AdaptiveLodEvaluator.Evaluate(15.0, 1.8, 36.0, 900.0, lod, false, 1.0, cfg);
        Assert.Equal(EquipmentVisualLod.Lod1Diorama, lod);

        // Move clearly closer than 13.6m (11.0m) -> upgrades cleanly back to LOD 0
        lod = AdaptiveLodEvaluator.Evaluate(11.0, 1.8, 36.0, 900.0, lod, false, 1.0, cfg);
        Assert.Equal(EquipmentVisualLod.Lod0Technical, lod);
    }

    [Fact]
    public void SelectionBoost_PromotesSelectedEquipmentToDetailedLod()
    {
        EquipmentVisualLod boostedNear = AdaptiveLodEvaluator.Evaluate(45.0, 1.2, 36.0, 900.0, EquipmentVisualLod.Lod2Simplified, isSelected: true, qualityLodBias: 0.72);
        Assert.Equal(EquipmentVisualLod.Lod0Technical, boostedNear);

        EquipmentVisualLod boostedFar = AdaptiveLodEvaluator.Evaluate(120.0, 1.2, 36.0, 900.0, EquipmentVisualLod.Lod3Aggregate, isSelected: true, qualityLodBias: 0.72);
        Assert.Equal(EquipmentVisualLod.Lod1Diorama, boostedFar);
    }

    [Fact]
    public void WorldPortTransform_YawRotationPreservesExactMetricDistance()
    {
        EquipmentEntity eq0 = new(new StableId("p0"), SamplePumpCatalog(), "SEC-01", "U-01", "P0", SpatialTransform.FromPosition(0, 0, 0, 0));
        EquipmentEntity eq180 = new(new StableId("p180"), SamplePumpCatalog(), "SEC-01", "U-01", "P180", SpatialTransform.FromPosition(0, 0, 0, 180));

        Vec3D p0 = eq0.GetWorldPortPosition("suction");
        Vec3D p180 = eq180.GetWorldPortPosition("suction");
        Assert.Equal(-0.85, p0.X, precision: 6);
        Assert.Equal(0.85, p180.X, precision: 6);
        Assert.Equal(p0.Y, p180.Y, precision: 6);
    }
}
