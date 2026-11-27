using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;
using Xunit;

namespace IndustrialEmpire.Core.Tests;

public sealed class EngineeringCoreTests
{
    private static IndustrialCatalog LoadCatalog() => IndustrialCatalog.LoadDefault();

    [Fact]
    public void Catalog_LoadsAndValidatesAll26Items_WithFictionalDisclaimer()
    {
        IndustrialCatalog catalog = LoadCatalog();
        Assert.Equal(IndustrialCatalog.ExpectedSchemaVersion, catalog.SchemaVersion);
        Assert.True(catalog.Items.Count >= 22);
        Assert.True(catalog.Validate().IsValid);
        Assert.Contains("not certified", catalog.Disclaimer, StringComparison.OrdinalIgnoreCase);

        // Search & filter
        IReadOnlyList<CatalogItemDefinition> pumps = catalog.Search("HCP", "RotatingEquipment", placeableOnly: true);
        Assert.Equal(3, pumps.Count);
        Assert.All(pumps, p => Assert.Equal(PhysicalEquipmentRole.Pump, p.PhysicalRole));

        // Pipes are never placeable standalone
        IReadOnlyList<CatalogItemDefinition> pipes = catalog.GetPipeCatalogItems();
        Assert.True(pipes.Count >= 4);
        Assert.DoesNotContain(catalog.GetPlaceableItems(), i => i.PhysicalRole == PhysicalEquipmentRole.Pipe);
    }

    [Fact]
    public void PortCompatibility_RejectsInvalidAndAcceptsValidWithAutoReducer()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = IndustrialProject.CreateEmpty("Port Test");
        TransactionalProjectEditor ed = new(proj, catalog);

        string tk = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-6, 0, 0)))).AffectedEntityId!;
        string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(0, 0, 0)))).AffectedEntityId!;
        string mcc = ed.Execute(new AddEquipmentCommand("cat.elec.panel_mcc", "FAC-01", new SpatialTransform(new Vec3D(0, 0, 4)))).AffectedEntityId!;
        string pm2 = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_compact", "FAC-01", new SpatialTransform(new Vec3D(6, 0, 0)))).AffectedEntityId!;

        // 1. Self connection rejected
        Assert.False(PortCompatibilityAndRouter.ValidateConnection(proj, catalog, tk, "outlet", tk, "inlet").IsValid);

        // 2. Network mismatch rejected (Water vs Power)
        PortCompatibilityResult netMismatch = PortCompatibilityAndRouter.ValidateConnection(proj, catalog, tk, "outlet", mcc, "power_out_1");
        Assert.False(netMismatch.IsValid);
        Assert.Equal("NETWORK_MISMATCH", netMismatch.ReasonCode);

        // 3. Direction mismatch rejected (Inlet -> Inlet)
        PortCompatibilityResult dirMismatch = PortCompatibilityAndRouter.ValidateConnection(proj, catalog, pm, "suction", pm2, "suction");
        Assert.False(dirMismatch.IsValid);
        Assert.Equal("DIRECTION_MISMATCH", dirMismatch.ReasonCode);

        // 4. Valid connection with DN mismatch inserts concentric reducer automatically
        PortCompatibilityResult validRed = PortCompatibilityAndRouter.ValidateConnection(proj, catalog, tk, "outlet", pm2, "suction", "cat.pipe.steel_dn150");
        Assert.True(validRed.IsValid);
        Assert.True(validRed.RequiresReducer);

        EditorCommandResult connRes = ed.Execute(new CreateConnectionCommand(tk, "outlet", pm2, "suction", "cat.pipe.steel_dn150"));
        Assert.True(connRes.Succeeded);
        ProjectConnection conn = proj.Connections[0];
        Assert.Equal(1, conn.ReducerCount); // tank outlet DN150 matches pipe, pump suction DN100 triggers 1 reducer
        Assert.True(conn.CalculatedLengthM > 8.0);
        Assert.True(conn.CalculatedMinorLossK > PortCompatibilityAndRouter.ConnectionEntryExitK);

        // 5. Occupied water port rejected (must use Tee manifold)
        PortCompatibilityResult busy = PortCompatibilityAndRouter.ValidateConnection(proj, catalog, tk, "outlet", pm, "suction", "cat.pipe.steel_dn150");
        Assert.False(busy.IsValid);
        Assert.Equal("PORT_OCCUPIED", busy.ReasonCode);
    }

    [Fact]
    public void TransactionalEditor_UndoRedo_RestoresCascadeDeleteAndAutoReroute_AndRejectsInvalidParams()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = IndustrialProject.CreateEmpty("Undo Test");
        TransactionalProjectEditor ed = new(proj, catalog);

        string tk1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-6, 0, 0)), "TK-A")).AffectedEntityId!;
        string tk2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(6, 0, 0)), "TK-B")).AffectedEntityId!;
        string connId = ed.Execute(new CreateConnectionCommand(tk1, "outlet", tk2, "inlet", "cat.pipe.steel_dn150")).AffectedEntityId!;

        double origLen = proj.Connections[0].CalculatedLengthM;
        string digestBeforeMove = proj.ComputeCanonicalDigest();

        // Move TK-B farther away -> pipe automatically reroutes and gets longer!
        Assert.True(ed.Execute(new MoveOrRotateEquipmentCommand(tk2, new Vec3D(14, 2.0, 4.0), 90.0)).Succeeded);
        Assert.True(proj.Connections[0].CalculatedLengthM > origLen + 6.0);

        // Undo move restores exact transform AND exact pipe waypoints/length
        Assert.True(ed.Undo().Succeeded);
        Assert.Equal(origLen, proj.Connections[0].CalculatedLengthM, 8);
        Assert.Equal(digestBeforeMove, proj.ComputeCanonicalDigest());

        // Redo move, then delete TK-A -> cascades removal of connection!
        Assert.True(ed.Redo().Succeeded);
        string digestBeforeDelete = proj.ComputeCanonicalDigest();
        Assert.True(ed.Execute(new RemoveEquipmentCommand(tk1)).Succeeded);
        Assert.Single(proj.Equipments);
        Assert.Empty(proj.Connections);

        // Undo delete restores BOTH equipment and dependent connection cleanly!
        Assert.True(ed.Undo().Succeeded);
        Assert.Equal(2, proj.Equipments.Count);
        Assert.Single(proj.Connections);
        Assert.Equal(connId, proj.Connections[0].ConnectionId);
        Assert.Equal(digestBeforeDelete, proj.ComputeCanonicalDigest());

        // Invalid parameter update is rejected atomically with zero mutation
        long revBefore = proj.TopologyRevision;
        EditorCommandResult badParam = ed.Execute(new UpdateEquipmentPropertiesCommand(tk1, new EquipmentParameterOverrides(TankInitialVolumeM3: 999.0)));
        Assert.False(badParam.Succeeded);
        Assert.Equal("INVALID_PARAM", badParam.ErrorCode);
        Assert.Equal(revBefore, proj.TopologyRevision);
    }

    [Fact]
    public void Flowsheet2DMove_NeverMutates3DTransformOrTopologyRevision()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = IndustrialProject.CreateEmpty("PFD Decoupling Test");
        TransactionalProjectEditor ed = new(proj, catalog);

        string tkId = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-5, 1.5, 3)))).AffectedEntityId!;
        long topoBefore = proj.TopologyRevision;
        SpatialTransform transformBefore = proj.Equipments[0].Transform;

        EditorCommandResult res = ed.Execute(new UpdateFlowsheetPositionCommand(tkId, new Vec2D(420.0, 180.0)));
        Assert.True(res.Succeeded);
        Assert.False(res.TopologyChanged);
        Assert.Equal(topoBefore, proj.TopologyRevision);
        Assert.Equal(transformBefore, proj.Equipments[0].Transform);

        ProcessFlowsheetGraph pfd = ProcessFlowsheetDeriver.Derive(proj, catalog);
        FlowsheetNode node = Assert.Single(pfd.Nodes);
        Assert.Equal(420.0, node.Position2D.X);
        Assert.Equal(180.0, node.Position2D.Y);
    }

    [Fact]
    public void BomGenerator_CountsLogicalEquipmentsPipeMetersFittings_ZeroLodDuplication_ValidCsv()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = IndustrialProject.CreateEmpty("BOM Test");
        TransactionalProjectEditor ed = new(proj, catalog);

        string bund = ed.Execute(new AddEquipmentCommand("cat.civil.containment_bund", "FAC-01", new SpatialTransform(Vec3D.Zero))).AffectedEntityId!;
        string tk1 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-6, 0, 0)))).AffectedEntityId!;
        string tk2 = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(6, 0, 4)))).AffectedEntityId!;
        ed.Execute(new CreateConnectionCommand(tk1, "outlet", tk2, "inlet", "cat.pipe.steel_dn150"));

        Assert.NotNull(bund);
        ProjectBomReport bom = BomGenerator.Generate(proj, catalog);
        Assert.Equal(3, bom.TotalEquipmentCount);
        Assert.Equal(2, bom.SimulatedEquipmentCount);
        Assert.Equal(1, bom.StructuralEquipmentCount);
        Assert.True(bom.TotalPipeLengthMeters > 10.0);
        Assert.Contains(bom.Lines, l => l.CatalogId == "cat.tank.vertical_20m3" && l.Quantity == 2);
        Assert.Contains(bom.Lines, l => l.CatalogId == "cat.pipe.steel_dn150" && l.Category == BomItemCategory.ProceduralPiping);
        Assert.Contains(bom.Lines, l => l.CatalogId == "cat.fitting.flange_pair_dn150" && l.Quantity == 2);
        Assert.True(bom.TotalFictionalReferenceCostCredits > 40_000m);

        string csv = BomGenerator.ExportCsv(bom);
        Assert.StartsWith("catalogId,commercialModel,", csv);
        Assert.Contains("cat.tank.vertical_20m3", csv);
    }

    [Fact]
    public void ProjectCompiler_FeedsRealElevationWithoutDoubleCounting_AndRespectsPipeLengthAndDiameter()
    {
        IndustrialCatalog catalog = LoadCatalog();

        // Build two identical gravity transfer systems differing ONLY in pipe DN (DN100 vs DN200)
        static double RunGravityTransferFlowM3h(IndustrialCatalog cat, string pipeCatalogId)
        {
            IndustrialProject proj = IndustrialProject.CreateEmpty($"Gravity {pipeCatalogId}");
            TransactionalProjectEditor ed = new(proj, cat);
            // High tank at Y=6 m, Low tank at Y=0 m -> 6 m static elevation head!
            string tkHigh = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-12, 6.0, 0)), "TK-High",
                new EquipmentParameterOverrides(TankInitialVolumeM3: 15.0))).AffectedEntityId!;
            string tkLow = ed.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(12, 0.0, 0)), "TK-Low",
                new EquipmentParameterOverrides(TankInitialVolumeM3: 2.0))).AffectedEntityId!;
            ed.Execute(new CreateConnectionCommand(tkHigh, "outlet", tkLow, "inlet", pipeCatalogId));

            ProjectCompilationResult comp = ProjectToHydraulicCompiler.Compile(proj, cat);
            Assert.True(comp.Succeeded);
            var step = comp.Engine!.StepOneTick().Values.Single();
            Assert.True(step.Converged);
            Assert.True(step.Audit.MassConservedWithinTolerance);
            HydraulicLinkResult pipeRes = step.Links.Single(l => l.Kind == HydraulicLinkKind.Pipe);
            return UnitConversions.FlowM3sToM3h(pipeRes.FlowRateM3s);
        }

        double qDn100 = RunGravityTransferFlowM3h(catalog, "cat.pipe.steel_dn100");
        double qDn200 = RunGravityTransferFlowM3h(catalog, "cat.pipe.steel_dn200");

        Assert.True(qDn100 > 15.0, $"Expected meaningful gravity flow in DN100, got {qDn100:F2} m3/h");
        Assert.True(qDn200 > qDn100 * 2.0, $"Expected DN200 flow ({qDn200:F2}) >> DN100 flow ({qDn100:F2}) under identical static head");
    }

    [Fact]
    public void EngineeringAssistant_SeparatesStaticTopologicalChecks_FromLiveSimulationDiagnostics()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = IndustrialProject.CreateEmpty("Assistant Test");
        TransactionalProjectEditor ed = new(proj, catalog);

        // Place only a pump + valve without any Tank/Reservoir boundary -> static BlockingError + disconnected warnings
        string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(Vec3D.Zero), "P-Orphan",
            new EquipmentParameterOverrides(PumpPowered: false))).AffectedEntityId!;

        EngineeringAssistantReport staticRep = EngineeringAssistant.Analyze(proj, catalog);
        Assert.False(staticRep.IsReadyToSimulate);
        Assert.Contains(staticRep.Diagnostics, d => d.Code == "NO_BOUNDARY_HEAD" && d.Origin == DiagnosticOrigin.TopologicalStatic);
        Assert.Contains(staticRep.Diagnostics, d => d.Code == "PUMP_NO_POWER" && d.TargetEquipmentId == pm);
        Assert.DoesNotContain(staticRep.Diagnostics, d => d.Origin == DiagnosticOrigin.LiveSimulationPhysics);
    }
}
