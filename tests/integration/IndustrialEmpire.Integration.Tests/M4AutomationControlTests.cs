using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Automation;
using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;
using Xunit;

namespace IndustrialEmpire.Integration.Tests;

public sealed class M4AutomationControlTests
{
    private static IndustrialCatalog LoadCatalog() => IndustrialCatalog.LoadDefault();

    [Fact]
    public void AutomatedShowcase_CompilesExecutesSequencedTransfer_ConservesMass_AndCountsPlcInBomWithoutLodDuplication()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = AutomationBenchmarkFactory.CreateAutomatedShowcaseProject(catalog);

        // BOM includes VC-300 PLC exactly once (zero LOD duplication!)
        ProjectBomReport bom = BomGenerator.Generate(proj, catalog);
        Assert.Contains(bom.Lines, l => l.CatalogId == "cat.plc.modular_vc300" && l.Quantity == 1 && l.Category == BomItemCategory.CatalogSimulatedEquipment);

        ProjectAutomationCompilationResult comp = ProjectToAutomationCompiler.CompileAll(proj, catalog, seed: 20260501UL, tickDtSeconds: 0.5);
        Assert.True(comp.HydraulicSucceeded);
        Assert.True(comp.AllControllersCompiled);
        AutomationExecutionEngine eng = comp.AutomationEngine!;
        Assert.Single(eng.Controllers);

        string tkRecv = proj.Equipments.First(e => e.DisplayName.Contains("TK-102")).Id.Value;
        double initVol = eng.Registry.Read($"{tkRecv}.volume_m3").RealValue;

        for (int t = 0; t < 60; t++)
        {
            eng.StepCoSimulationTick();
            Assert.All(eng.LatestHydraulicResults.Values, r =>
            {
                Assert.True(r.Converged);
                Assert.True(r.Audit.MassConservedWithinTolerance);
            });
        }

        double finalVol = eng.Registry.Read($"{tkRecv}.volume_m3").RealValue;
        Assert.True(finalVol > initVol + 1.0, $"Expected PLC-controlled transfer into TK-102 (init={initVol:F2}, final={finalVol:F2})");
        Assert.True(eng.Controllers[0].ExecutedScans >= 150); // 60 ticks * 0.5s = 30s @ 5 Hz = 150 scans!
    }

    [Fact]
    public void SaveLoadDuringActiveTimer_ProducesBitIdenticalContinuationAndPreservesM0M2M3M4Compatibility()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = AutomationChallengeLibrary.CreateStarterProject(AutomationChallengeId.A03_SequencingWithTimer, catalog, includeReferenceStrategy: true);

        string tempDir = Path.Combine(Path.GetTempPath(), $"ie-m4-persist-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);
        string projM4Path = Path.Combine(tempDir, "plant_m4.ieproj.json");
        string snapM4Path = Path.Combine(tempDir, "exec_m4.ieauto.json");
        string snapM2Path = Path.Combine(tempDir, "exec_m2.iesim.json");
        string snapM0Path = Path.Combine(tempDir, "exec_m0.json");

        try
        {
            ProjectJsonStore store = new();
            store.SaveProject(projM4Path, proj);
            IndustrialProject reloadedProj = store.LoadProject(projM4Path, catalog);
            Assert.Single(reloadedProj.Programs);

            // Run Engine A continuously for 16 ticks
            var compA = ProjectToAutomationCompiler.CompileAll(proj, catalog, seed: 9999UL, tickDtSeconds: 0.5);
            var engA = compA.AutomationEngine!;
            // Step 2 ticks (1.0 s — right in the middle of the 2.0 s TON timer!)
            engA.StepCoSimulationTick();
            engA.StepCoSimulationTick();

            // Save M4 snapshot mid-timer!
            store.SaveAutomationSnapshot(snapM4Path, engA.CreateSnapshot());

            // Continue Engine A for 14 more ticks
            for (int t = 0; t < 14; t++) engA.StepCoSimulationTick();
            string digestA = engA.ComputeCanonicalDigest();

            // Restore into fresh Engine B from saved project + mid-timer M4 snapshot and continue 14 ticks
            var compB = ProjectToAutomationCompiler.CompileAll(reloadedProj, catalog, seed: 1111UL, tickDtSeconds: 0.5);
            var engB = compB.AutomationEngine!;
            engB.RestoreSnapshot(store.LoadAutomationSnapshot(snapM4Path));
            for (int t = 0; t < 14; t++) engB.StepCoSimulationTick();
            string digestB = engB.ComputeCanonicalDigest();

            Assert.Equal(digestA, digestB);

            // Verify unified compatibility loader across M0, M2, M4 project, and M4 execution snapshot!
            SimulationWorkspaceService m0Ws = SimulationWorkspaceService.CreateDefaultM0Workspace(123UL);
            m0Ws.Execute(new StepSimulationCommand(5));
            m0Ws.SaveToStore(new ExperimentalJsonStateStore(), snapM0Path);
            new HydraulicJsonStateStore().SaveHydraulic(snapM2Path, engA.Hydraulics!.CreateSnapshot());

            Assert.Equal(DetectedSaveArtifactKind.LegacyM0SimulationSnapshot, store.LoadAnyCompatible(snapM0Path, catalog).Kind);
            Assert.Equal(DetectedSaveArtifactKind.M2HydraulicExecutionSnapshot, store.LoadAnyCompatible(snapM2Path, catalog).Kind);
            Assert.Equal(DetectedSaveArtifactKind.M4EditableAutomationProject, store.LoadAnyCompatible(projM4Path, catalog).Kind);
            Assert.Equal(DetectedSaveArtifactKind.M4AutomationExecutionSnapshot, store.LoadAnyCompatible(snapM4Path, catalog).Kind);
        }
        finally
        {
            if (Directory.Exists(tempDir)) Directory.Delete(tempDir, recursive: true);
        }
    }

    [Fact]
    public void ControllerRunStopFaultPolicies_AndEquipmentDeletionDiagnostics_WorkDeterministically()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = AutomationChallengeLibrary.CreateStarterProject(AutomationChallengeId.A01_PermissivePumpStart, catalog, includeReferenceStrategy: true);
        string pumpId = proj.Equipments.First(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump).Id.Value;

        var comp = ProjectToAutomationCompiler.CompileAll(proj, catalog);
        AutomationExecutionEngine eng = comp.AutomationEngine!;
        VirtualControllerRuntime ctrl = eng.Controllers[0];

        // RUN -> pump starts
        for (int i = 0; i < 4; i++) eng.StepCoSimulationTick();
        Assert.True(eng.Registry.Read($"{pumpId}.running").BoolValue);

        // STOP with SafeFallback -> pump stops and PLC_STOPPED alarm raises!
        ctrl.StopPolicy = OutputStopPolicy.SafeFallback;
        ctrl.RunState = PlcRunState.Stop;
        for (int i = 0; i < 4; i++) eng.StepCoSimulationTick();
        Assert.False(eng.Registry.Read($"{pumpId}.running").BoolValue);
        Assert.Contains(eng.AlarmManager.Alarms.Values, a => a.Code == "PLC_STOPPED" && a.State == AlarmLifecycleState.ActiveUnacked);

        // Removing the pump from editable project triggers BROKEN_AUTOMATION_TAG_REF in EngineeringAssistant!
        TransactionalProjectEditor ed = new(proj, catalog);
        Assert.True(ed.Execute(new RemoveEquipmentCommand(pumpId)).Succeeded);
        EngineeringAssistantReport rep = EngineeringAssistant.Analyze(proj, catalog);
        Assert.Contains(rep.Diagnostics, d => d.Code == "BROKEN_AUTOMATION_TAG_REF" && d.Severity == DiagnosticSeverity.BlockingError);
    }

    [Fact]
    public void TemplateRemapping_RejectsNonexistentEquipment_AndAppliesCleanlyToValidPlant()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = AutomationChallengeLibrary.CreateStarterProject(AutomationChallengeId.A01_PermissivePumpStart, catalog, includeReferenceStrategy: false);
        string plcId = proj.Equipments.First(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Controller).Id.Value;
        string tkId = proj.Equipments.First(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Tank).Id.Value;
        string pmId = proj.Equipments.First(e => catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump).Id.Value;

        var tpl = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.PermissiveInterlockPump);
        var bad = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, proj, plcId, new Dictionary<string, string> { ["SRC_TANK"] = "tank.nonexistent", ["PUMP"] = pmId });
        Assert.False(bad.Succeeded);

        var ok = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, proj, plcId, new Dictionary<string, string> { ["SRC_TANK"] = tkId, ["PUMP"] = pmId });
        Assert.True(ok.Succeeded);
        Assert.NotNull(ok.Program);
    }

    [Fact]
    public void AllSevenAutomationChallenges_A01ThroughA07_PassWithRealPlcAndHydraulicPhysics()
    {
        IndustrialCatalog catalog = LoadCatalog();
        foreach (AutomationChallengeDefinition def in AutomationChallengeLibrary.All)
        {
            IndustrialProject proj = AutomationChallengeLibrary.CreateStarterProject(def.Id, catalog, includeReferenceStrategy: true);
            AutomationChallengeResult res = AutomationChallengeLibrary.Evaluate(def.Id, proj, catalog);
            Assert.True(res.AllPassed, $"Challenge {def.Code} failed: {res.SummaryEn} | " +
                string.Join("; ", res.Criteria.Select(c => $"{c.LabelEn}={c.Passed}({c.MeasuredText})")));
        }
    }

    [Fact]
    public void MultiFrequencyControllers_RemainDeterministicRegardlessOfPresentationFps()
    {
        IndustrialCatalog catalog = LoadCatalog();
        IndustrialProject proj = AutomationChallengeLibrary.CreateStarterProject(AutomationChallengeId.A07_MultiUnitConcurrentPlcs, catalog, includeReferenceStrategy: true);

        var engA = ProjectToAutomationCompiler.CompileAll(proj, catalog, seed: 5555UL, tickDtSeconds: 0.5).AutomationEngine!;
        var engB = ProjectToAutomationCompiler.CompileAll(proj, catalog, seed: 5555UL, tickDtSeconds: 0.5).AutomationEngine!;

        // Simulate identical 10.0s across two wildly different presentation frame cadences (10 FPS vs 100 FPS):
        // fixed-step accumulator triggers exact 0.5s co-simulation ticks independently of FPS!
        double accA = 0.0;
        for (int f = 0; f < 100; f++) // 100 frames @ 0.10s (10 FPS) = 10.0s
        {
            accA += 0.10;
            while (accA + 1e-12 >= 0.5) { accA -= 0.5; engA.StepCoSimulationTick(); }
        }

        double accB = 0.0;
        for (int f = 0; f < 1000; f++) // 1000 frames @ 0.01s (100 FPS) = 10.0s
        {
            accB += 0.01;
            while (accB + 1e-12 >= 0.5) { accB -= 0.5; engB.StepCoSimulationTick(); }
        }

        Assert.Equal(20, engA.Controllers[0].ExecutedScans); // 2 Hz * 10 s
        Assert.Equal(50, engA.Controllers[1].ExecutedScans); // 5 Hz * 10 s
        Assert.Equal(20, engB.Controllers[0].ExecutedScans);
        Assert.Equal(50, engB.Controllers[1].ExecutedScans);
        Assert.Equal(engA.ComputeCanonicalDigest(), engB.ComputeCanonicalDigest());
    }
}
