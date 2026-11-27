using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;
using Xunit;

namespace IndustrialEmpire.Integration.Tests;

public sealed class M3EngineeringWorkspaceTests
{
    private static IndustrialCatalog LoadCatalog() => IndustrialCatalog.LoadDefault();

    [Fact]
    public void ShowcaseProject_CompilesSimulatesConservesMass_AndUpdatesFlowsheetLive()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = ProjectBenchmarkFactory.CreateShowcaseTransferProject(catalog);

        EngineeringAssistantReport preCheck = EngineeringAssistant.Analyze(proj, catalog);
        Assert.True(preCheck.IsReadyToSimulate);
        Assert.Equal(0, preCheck.BlockingErrorCount);

        ProjectCompilationResult comp = ProjectToHydraulicCompiler.Compile(proj, catalog, seed: 4242UL, tickDtSeconds: 0.5);
        Assert.True(comp.Succeeded);
        Assert.NotNull(comp.Engine);

        IReadOnlyDictionary<string, HydraulicStepResult>? last = null;
        for (int t = 0; t < 40; t++)
        {
            last = comp.Engine!.StepOneTick();
            foreach (HydraulicStepResult r in last.Values)
            {
                Assert.True(r.Converged);
                Assert.True(r.Audit.MassConservedWithinTolerance);
            }
        }

        HydraulicStepResult netRes = last!.Values.Single();
        HydraulicTankResult tkFeed = netRes.Tanks.First(t => t.NodeId.Contains("tank.003"));
        HydraulicTankResult tkRecv = netRes.Tanks.First(t => t.NodeId.Contains("tank.012"));
        Assert.True(tkFeed.VolumeM3 < 15.5, "Feed tank should drain during transfer");
        Assert.True(tkRecv.VolumeM3 > 3.5, "Receiver tank should fill during transfer");

        // Live 2D flowsheet carries real flow & tank fill percentages
        ProcessFlowsheetGraph pfd = ProcessFlowsheetDeriver.Derive(proj, catalog, comp, last);
        Assert.Contains(pfd.Edges, e => e.NetworkType == PortNetworkType.Water && e.LiveFlowM3h > 20.0);
        Assert.Contains(pfd.Nodes, n => n.Role == PhysicalEquipmentRole.Tank && n.TelemetryShort.Contains('%'));
    }

    [Fact]
    public void ProjectPersistence_SeparatesEditableProjectFromRuntimeSnapshot_AndLoadsM0M2M3Compatibly()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = ProjectBenchmarkFactory.CreateShowcaseTransferProject(catalog);

        string tempDir = Path.Combine(Path.GetTempPath(), $"ie-m3-persist-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string projFile = Path.Combine(tempDir, "plant.ieproj.json");
        string simFile = Path.Combine(tempDir, "runtime.iesim.json");
        string m0File = Path.Combine(tempDir, "legacy_m0.json");

        try
        {
            ProjectJsonStore projectStore = new();
            projectStore.SaveProject(projFile, proj);
            // Save a second time to verify .bak rotation
            projectStore.SaveProject(projFile, proj);
            Assert.True(File.Exists(projFile + ".bak"));

            IndustrialProject reloadedProj = projectStore.LoadProject(projFile, catalog);
            Assert.Equal(proj.ComputeCanonicalDigest(), reloadedProj.ComputeCanonicalDigest());
            Assert.Equal(proj.Equipments.Count, reloadedProj.Equipments.Count);
            Assert.Equal(proj.Connections.Count, reloadedProj.Connections.Count);

            // Runtime physics execution snapshot is saved separately via HydraulicJsonStateStore
            ProjectCompilationResult compA = ProjectToHydraulicCompiler.Compile(reloadedProj, catalog, seed: 777UL);
            compA.Engine!.StepTicks(20);
            HydraulicJsonStateStore simStore = new();
            simStore.SaveHydraulic(simFile, compA.Engine.CreateSnapshot());

            // Reloading the editable project still starts fresh (zero transient runtime pollution!)
            IndustrialProject freshAgain = projectStore.LoadProject(projFile, catalog);
            ProjectCompilationResult compFresh = ProjectToHydraulicCompiler.Compile(freshAgain, catalog, seed: 777UL);
            Assert.Equal(0, compFresh.Engine!.Clock.Tick);

            // Save a legacy M0 snapshot and verify unified compatibility loader handles all 3 schemas!
            SimulationWorkspaceService m0Ws = SimulationWorkspaceService.CreateDefaultM0Workspace(1234UL);
            m0Ws.Execute(new StepSimulationCommand(5));
            m0Ws.SaveToStore(new ExperimentalJsonStateStore(), m0File);

            UnifiedCompatibleEnvelope envM3 = projectStore.LoadAnyCompatible(projFile, catalog);
            UnifiedCompatibleEnvelope envM2 = projectStore.LoadAnyCompatible(simFile, catalog);
            UnifiedCompatibleEnvelope envM0 = projectStore.LoadAnyCompatible(m0File, catalog);

            Assert.Equal(DetectedSaveArtifactKind.M3EditableEngineeringProject, envM3.Kind);
            Assert.Equal(DetectedSaveArtifactKind.M2HydraulicExecutionSnapshot, envM2.Kind);
            Assert.Equal(DetectedSaveArtifactKind.LegacyM0SimulationSnapshot, envM0.Kind);
            Assert.NotNull(envM3.M3Project);
            Assert.NotNull(envM2.M2HydraulicSnapshot);
            Assert.NotNull(envM0.LegacyM0Snapshot);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void AllFiveOpenEndedEngineeringChallenges_PassWithValidPlayerDesigns()
    {
        IndustrialCatalog catalog = LoadCatalog();

        // C01: Gravity or pumped tank-to-tank transfer
        {
            IndustrialProject p = EngineeringChallengeLibrary.CreateStarterProject(EngineeringChallengeId.C01_TankToTankTransfer, catalog);
            TransactionalProjectEditor ed = new(p, catalog);
            string tk1 = p.Equipments[0].Id.Value;
            string tk2 = p.Equipments[1].Id.Value;
            string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(Vec3D.Zero))).AffectedEntityId!;
            ed.Execute(new CreateConnectionCommand(tk1, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(pm, "discharge", tk2, "inlet", "cat.pipe.steel_dn150"));
            ChallengeEvaluationResult eval = EngineeringChallengeLibrary.Evaluate(EngineeringChallengeId.C01_TankToTankTransfer, p, catalog, evaluationTicks: 180);
            Assert.True(eval.AllPassed, eval.SummaryEn);
        }

        // C02: Pump selection for >= 45 m3/h process demand
        {
            IndustrialProject p = EngineeringChallengeLibrary.CreateStarterProject(EngineeringChallengeId.C02_PumpSelectionForDemand, catalog);
            TransactionalProjectEditor ed = new(p, catalog);
            string tk = p.Equipments[0].Id.Value;
            string cn = p.Equipments[1].Id.Value;
            string pm = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-2, 0, 0)))).AffectedEntityId!;
            ed.Execute(new CreateConnectionCommand(tk, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(pm, "discharge", cn, "inlet", "cat.pipe.steel_dn150"));
            ChallengeEvaluationResult eval = EngineeringChallengeLibrary.Evaluate(EngineeringChallengeId.C02_PumpSelectionForDemand, p, catalog);
            Assert.True(eval.AllPassed, eval.SummaryEn);
        }

        // C03: Branched multi-consumer distribution using Tee manifold
        {
            IndustrialProject p = EngineeringChallengeLibrary.CreateStarterProject(EngineeringChallengeId.C03_BranchedMultiConsumer, catalog);
            TransactionalProjectEditor ed = new(p, catalog);
            string tk = p.Equipments[0].Id.Value;
            string pm = p.Equipments[1].Id.Value;
            string cA = p.Equipments[2].Id.Value;
            string cB = p.Equipments[3].Id.Value;
            string tee = ed.Execute(new AddEquipmentCommand("cat.fitting.tee_manifold_dn150", "FAC-01", new SpatialTransform(new Vec3D(2, 0, 0)))).AffectedEntityId!;
            ed.Execute(new CreateConnectionCommand(tk, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(pm, "discharge", tee, "port_a", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(tee, "port_b", cA, "inlet", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(tee, "port_branch", cB, "inlet", "cat.pipe.steel_dn150"));
            ChallengeEvaluationResult eval = EngineeringChallengeLibrary.Evaluate(EngineeringChallengeId.C03_BranchedMultiConsumer, p, catalog);
            Assert.True(eval.AllPassed, eval.SummaryEn);
        }

        // C04: Pipe diameter comparison — starter DN100 has higher headloss, upgrading to DN200 passes!
        {
            IndustrialProject p = EngineeringChallengeLibrary.CreateStarterProject(EngineeringChallengeId.C04_PipeDiameterComparison, catalog);
            ChallengeEvaluationResult starterEval = EngineeringChallengeLibrary.Evaluate(EngineeringChallengeId.C04_PipeDiameterComparison, p, catalog);
            Assert.False(starterEval.AllPassed, "Starter DN100 should have excessive headloss before player optimizes pipe DN");

            TransactionalProjectEditor ed = new(p, catalog);
            foreach (ProjectConnection c in p.Connections.ToList())
            {
                ed.Execute(new UpdatePipeConnectionCommand(c.ConnectionId, "cat.pipe.steel_dn200"));
            }
            ChallengeEvaluationResult upgradedEval = EngineeringChallengeLibrary.Evaluate(EngineeringChallengeId.C04_PipeDiameterComparison, p, catalog);
            Assert.True(upgradedEval.AllPassed, upgradedEval.SummaryEn);
        }

        // C05: Parallel pumps with check valves
        {
            IndustrialProject p = EngineeringChallengeLibrary.CreateStarterProject(EngineeringChallengeId.C05_ParallelPumpsWithCheckValves, catalog);
            TransactionalProjectEditor ed = new(p, catalog);
            string tk = p.Equipments[0].Id.Value;
            string cn = p.Equipments[1].Id.Value;
            string tSuc = ed.Execute(new AddEquipmentCommand("cat.fitting.tee_manifold_dn150", "FAC-01", new SpatialTransform(new Vec3D(-8, 0, 0)))).AffectedEntityId!;
            string p1 = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-3, 0, -3)))).AffectedEntityId!;
            string p2 = ed.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-3, 0, 3)))).AffectedEntityId!;
            string ck1 = ed.Execute(new AddEquipmentCommand("cat.valve.check_dn150", "FAC-01", new SpatialTransform(new Vec3D(2, 0, -3)))).AffectedEntityId!;
            string ck2 = ed.Execute(new AddEquipmentCommand("cat.valve.check_dn150", "FAC-01", new SpatialTransform(new Vec3D(2, 0, 3)))).AffectedEntityId!;
            string tDis = ed.Execute(new AddEquipmentCommand("cat.fitting.tee_manifold_dn150", "FAC-01", new SpatialTransform(new Vec3D(7, 0, 0)))).AffectedEntityId!;

            ed.Execute(new CreateConnectionCommand(tk, "outlet", tSuc, "port_a", "cat.pipe.steel_dn200"));
            ed.Execute(new CreateConnectionCommand(tSuc, "port_b", p1, "suction", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(tSuc, "port_branch", p2, "suction", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(p1, "discharge", ck1, "inlet", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(p2, "discharge", ck2, "inlet", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(ck1, "outlet", tDis, "port_a", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(ck2, "outlet", tDis, "port_branch", "cat.pipe.steel_dn150"));
            ed.Execute(new CreateConnectionCommand(tDis, "port_b", cn, "inlet", "cat.pipe.steel_dn200"));

            ChallengeEvaluationResult eval = EngineeringChallengeLibrary.Evaluate(EngineeringChallengeId.C05_ParallelPumpsWithCheckValves, p, catalog);
            Assert.True(eval.AllPassed, eval.SummaryEn);
        }
    }

    [Fact]
    public void ComplementaryM2PhysicsAudit_ValidatesPumpPowerEfficiencyAndEnergyIntegrationQuantitatively()
    {
        // Section 22: explicit quantitative validation of hydraulic power P_h = rho*g*Q*H, electrical power, efficiency, and energy integral
        HydraulicScenarioBundle h04 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H04_PumpSystemCurve, seed: 20260301UL, tickDtSeconds: 0.5);
        double expectedElecJ = 0.0;
        double expectedHydJ = 0.0;
        const int ticks = 80;
        HydraulicLinkResult? lastPump = null;

        for (int t = 0; t < ticks; t++)
        {
            HydraulicStepResult step = h04.Engine.StepOneTick().Values.Single();
            Assert.True(step.Converged);
            Assert.True(step.Audit.MassConservedWithinTolerance);
            HydraulicLinkResult pump = step.Links.Single(l => l.Kind == HydraulicLinkKind.Pump);
            lastPump = pump;

            // Check instantaneous P_h = rho * g * Q * H_gain
            double expectedPh = FluidProperties.IndustrialWater20C.DensityKgPerM3
                * PhysicalConstants.StandardGravity
                * Math.Max(0.0, pump.FlowRateM3s)
                * Math.Max(0.0, pump.PumpHeadGainM);
            Assert.InRange(Math.Abs(pump.HydraulicPowerW - expectedPh), 0.0, 1.0e-3);
            Assert.True(pump.ElectricalPowerW > pump.HydraulicPowerW, "Electrical input power must exceed hydraulic output power (eta < 1)");

            expectedElecJ += pump.ElectricalPowerW * 0.5;
            expectedHydJ += pump.HydraulicPowerW * 0.5;
        }

        HydraulicNetworkRuntime rt = h04.Engine.Networks.First();
        Assert.InRange(Math.Abs(rt.CumulativeElectricalEnergyJ - expectedElecJ), 0.0, 1.0e-2);
        Assert.InRange(Math.Abs(rt.CumulativeHydraulicEnergyJ - expectedHydJ), 0.0, 1.0e-2);
        double eff = lastPump!.HydraulicPowerW / lastPump.ElectricalPowerW;
        Assert.InRange(eff, 0.30, 0.90);
    }

    [Fact]
    public void MultiFacilityProject_CompilesIndependentAndCoupledInstallationsCorrectly()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = ProjectBenchmarkFactory.CreateProgressiveScaleProject(catalog, targetEquipments: 25);

        Assert.Equal(25, proj.Equipments.Count);
        Assert.Equal(20, proj.Connections.Count);

        ProjectCompilationResult comp = ProjectToHydraulicCompiler.Compile(proj, catalog);
        Assert.True(comp.Succeeded);
        Assert.Equal(5, comp.Engine!.Networks.Count); // 5 independent 5-equipment cells -> 5 concurrent ISC networks

        var step = comp.Engine.StepOneTick();
        Assert.Equal(5, step.Count);
        Assert.All(step.Values, r =>
        {
            Assert.True(r.Converged);
            Assert.True(r.Audit.MassConservedWithinTolerance);
        });
    }
}
