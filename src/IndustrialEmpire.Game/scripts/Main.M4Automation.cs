using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using IndustrialEmpire.Application.Automation;
using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;
using AutoSignalQuality = IndustrialEmpire.Core.Automation.SignalQuality;

namespace IndustrialEmpire.Game;

/// <summary>
/// M4 Automation & Control extension for Main (0.5.0):
/// - Integrates pure .NET AutomationExecutionEngine (multi-PLC, FBD compiler, deterministic scan cycle,
///   Manual/Auto/Fault arbitration, ISA-101 Alarms, Trends, Commissioning Forcing) into M3 Test Mode & UI.
/// - Hosts AutomationWorkspacePanel (Visual FBD Editor + Online Monitor + ISA-101 HMI + A01–A07 Challenges).
/// - Provides --m4-bench (--m4-equipments 25|100|500|1000), --m4-capture (12 Visual QA PNGs),
///   and --m4-auto-video-frames (real PLC automation sequence frames for FFmpeg MP4).
/// </summary>
public partial class Main
{
    private AutomationWorkspacePanel _automationPanel = null!;
    private ProjectAutomationCompilationResult? _m4Compiled;
    private AutomationExecutionEngine? _m4Engine;
    private double _m4SimAccumulatorSec;
    private double _m4HmiUiTimerSec;
    private string _m4FbdTemplatePath = "";
    private string _m4SaveExecSnapshotPath = "";

    private bool _benchM4Mode;
    private int _benchM4Equipments = 25;

    private void InitializeM4Automation()
    {
        string userDir = OS.GetUserDataDir();
        _m4FbdTemplatePath = Path.Combine(userDir, "m4_fbd_template.iefbd.json");
        _m4SaveExecSnapshotPath = Path.Combine(userDir, "m4_execution_snapshot.ieauto.json");

        _automationPanel = new AutomationWorkspacePanel { Name = "AutomationWorkspacePanel" };
        AddChild(_automationPanel);

        _workspaceUi.AutomationPanelRequested += tabIdx =>
        {
            _automationPanel.SetLanguage(_workspaceUi.CurrentLanguage);
            _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine, compileDiags: GetActiveCompileDiags());
            _automationPanel.SelectMainTab(tabIdx);
            _automationPanel.SetPanelVisible(true);
        };
        _workspaceUi.LoadAutomatedShowcaseRequested += OnLoadAutomatedShowcaseProject;
        _workspaceUi.LanguageChanged += lang => _automationPanel.SetLanguage(lang);

        _automationPanel.CloseRequested += () => _automationPanel.SetPanelVisible(false);

        _automationPanel.ProgramChangedAndCompileRequested += (ctrlId, candidateProg) =>
        {
            if (_m4Engine is not null && _m4Engine.GetController(ctrlId) is VirtualControllerRuntime liveCtrl)
            {
                // Online safe promotion: if compilation fails, previous working program remains active!
                FbdCompileResult res = liveCtrl.TryCompileAndPromote(candidateProg, _m4Engine.Registry, resetMemory: false);
                _automationPanel.ShowCompileDiagnostics(res.Diagnostics);
                if (res.Succeeded)
                {
                    _m3Project.AddOrReplaceProgram(candidateProg);
                    _automationPanel.SetPanelStatus($"✓ Programa '{candidateProg.Name}' compilado e promovido ao vivo em {ctrlId} ({res.Plan!.Steps.Length} blocos).");
                }
                else
                {
                    _automationPanel.SetPanelStatus($"✗ Erro de compilação ({res.Diagnostics.Count(d => d.Severity == ProgramDiagnosticSeverity.Error)} erro(s)) — programa anterior preservado no CLP!");
                }
            }
            else
            {
                // Offline compile check in Build Mode using dry-run registry
                ProjectAutomationCompilationResult dry = ProjectToAutomationCompiler.CompileAll(_m3Project, _m3Catalog);
                SignalRegistry reg = dry.AutomationEngine?.Registry ?? new SignalRegistry();
                CatalogItemDefinition? plcCat = _m3Project.TryGetEquipment(ctrlId, out ProjectEquipment pe) && _m3Catalog.TryGetItem(pe.CatalogId, out CatalogItemDefinition c) ? c : null;
                FbdCompileResult res = FbdProgramCompiler.Compile(candidateProg, reg, plcCat?.ControllerDefaults?.ToHardwareSpec());
                _automationPanel.ShowCompileDiagnostics(res.Diagnostics);
                if (res.Succeeded)
                {
                    _m3Project.AddOrReplaceProgram(candidateProg);
                    _automationPanel.SetPanelStatus($"✓ Programa '{candidateProg.Name}' validado e salvo no projeto editável ({res.Plan!.Steps.Length} blocos).");
                }
                else
                {
                    _automationPanel.SetPanelStatus($"✗ Erro de compilação ({res.Diagnostics.Count(d => d.Severity == ProgramDiagnosticSeverity.Error)} erro(s)) — corrija antes de promover.");
                }
            }
        };

        _automationPanel.AssistedStrategyRequested += (ctrlId, stratId) =>
        {
            FbdProgramTemplate tpl = AutomationStrategyLibrary.CreateTemplate(stratId);
            Dictionary<string, string> autoMap = BuildAutoPlaceholderMapForProject(_m3Project, _m3Catalog);
            var (ok, generatedProg, errMsg) = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(tpl, _m3Project, ctrlId, autoMap);
            if (!ok || generatedProg is null)
            {
                _automationPanel.SetPanelStatus($"✗ Estratégia não aplicável à planta atual: {errMsg}");
                return;
            }
            _m3Project.AddOrReplaceProgram(generatedProg);
            if (_m4Engine is not null && _m4Engine.GetController(ctrlId) is VirtualControllerRuntime liveCtrl)
            {
                FbdCompileResult cr = liveCtrl.TryCompileAndPromote(generatedProg, _m4Engine.Registry, resetMemory: true);
                _automationPanel.ShowCompileDiagnostics(cr.Diagnostics);
            }
            _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine, ctrlId);
            _automationPanel.SetPanelStatus($"✓ Estratégia '{tpl.NamePt}' gerada como FBD real editável ({generatedProg.Blocks.Count} blocos).");
        };

        _automationPanel.SaveFbdTemplateRequested += ctrlId =>
        {
            FbdProgramDefinition? prog = _m3Project.FindProgramForController(ctrlId);
            if (prog is null) { _automationPanel.SetPanelStatus("Nenhum programa encontrado para salvar."); return; }
            try
            {
                _m3ProjectStore.SaveFbdProgram(_m4FbdTemplatePath, prog);
                _automationPanel.SetPanelStatus($"Programa FBD salvo em '{Path.GetFileName(_m4FbdTemplatePath)}'.");
            }
            catch (Exception ex) { _automationPanel.SetPanelStatus($"Erro ao salvar FBD: {ex.Message}"); }
        };

        _automationPanel.LoadFbdTemplateRequested += ctrlId =>
        {
            if (!File.Exists(_m4FbdTemplatePath)) { _automationPanel.SetPanelStatus("Nenhum template FBD salvo ainda."); return; }
            try
            {
                FbdProgramDefinition loaded = _m3ProjectStore.LoadFbdProgram(_m4FbdTemplatePath);
                loaded.BoundControllerId = ctrlId;
                _m3Project.AddOrReplaceProgram(loaded);
                _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine, ctrlId);
                _automationPanel.SetPanelStatus($"Programa FBD '{loaded.Name}' carregado no controlador {ctrlId}.");
            }
            catch (Exception ex) { _automationPanel.SetPanelStatus($"Erro ao carregar FBD: {ex.Message}"); }
        };

        // Supervisory HMI & Commissioning events
        _automationPanel.ControllerRunStateRequested += (cid, st) =>
        {
            if (_m4Engine?.GetController(cid) is VirtualControllerRuntime c)
            {
                c.RunState = st;
                _automationPanel.RefreshLiveTelemetryOnly();
            }
        };
        _automationPanel.ControllerModeRequested += (cid, m) =>
        {
            if (_m4Engine?.GetController(cid) is VirtualControllerRuntime c)
            {
                c.OperationMode = m;
                _automationPanel.RefreshLiveTelemetryOnly();
            }
        };
        _automationPanel.ControllerStopPolicyRequested += (cid, pol) =>
        {
            if (_m4Engine?.GetController(cid) is VirtualControllerRuntime c)
            {
                c.StopPolicy = pol;
                _automationPanel.RefreshLiveTelemetryOnly();
            }
        };
        _automationPanel.ControllerScanHzRequested += (cid, hz) =>
        {
            if (_m4Engine?.GetController(cid) is VirtualControllerRuntime c)
            {
                c.ScanHz = Math.Clamp(hz, 0.5, c.Hardware.MaxScanHz);
                _automationPanel.RefreshLiveTelemetryOnly();
            }
        };
        _automationPanel.EquipmentModeRequested += (eid, m) =>
        {
            _m4Engine?.SetEquipmentMode(eid, m);
            _automationPanel.RefreshLiveTelemetryOnly();
        };
        _automationPanel.EquipmentManualCommandRequested += (eid, tagId, val) =>
        {
            if (_m4Engine is null) return;
            _m4Engine.SetEquipmentMode(eid, ControlOperationMode.Manual);
            _m4Engine.SetManualCommand(tagId, val);
            _automationPanel.SetPanelStatus($"Comando MANUAL aplicado em {tagId}.");
            _automationPanel.RefreshLiveTelemetryOnly();
        };
        _automationPanel.AlarmAckRequested += key =>
        {
            if (_m4Engine is null) return;
            _m4Engine.AlarmManager.Acknowledge(key, _m4Engine.CurrentSimTimeSec);
            _automationPanel.RefreshLiveTelemetryOnly();
        };
        _automationPanel.AlarmAckAllRequested += () =>
        {
            if (_m4Engine is null) return;
            int n = _m4Engine.AlarmManager.AcknowledgeAll(_m4Engine.CurrentSimTimeSec);
            _automationPanel.SetPanelStatus($"{n} alarme(s) reconhecido(s).");
            _automationPanel.RefreshLiveTelemetryOnly();
        };
        _automationPanel.CommissioningModeToggled += on =>
        {
            if (_m4Engine is null) return;
            _m4Engine.SetCommissioningMode(on);
            _automationPanel.SetPanelStatus(on
                ? "Modo Comissionamento Virtual ATIVO — sinais podem ser forçados (limpos automaticamente ao sair)."
                : "Modo Comissionamento encerrado — todos os sinais forçados foram liberados.");
            _automationPanel.RefreshLiveTelemetryOnly();
        };
        _automationPanel.CommissioningForceTagRequested += (tag, val) =>
        {
            if (_m4Engine is null) return;
            if (!_m4Engine.CommissioningModeActive) _m4Engine.SetCommissioningMode(true);
            _m4Engine.ForceSignalInCommissioning(tag, val);
            _automationPanel.SetPanelStatus($"Sinal '{tag}' FORÇADO em Comissionamento ({val.FormatShort()}).");
            _automationPanel.RefreshLiveTelemetryOnly();
        };
        _automationPanel.CommissioningReleaseTagRequested += tag =>
        {
            _m4Engine?.ReleaseForcedSignal(tag);
            _automationPanel.RefreshLiveTelemetryOnly();
        };
        _automationPanel.CommissioningClearAllRequested += () =>
        {
            _m4Engine?.Registry.ClearAllCommissioningForces();
            _automationPanel.SetPanelStatus("Todos os sinais forçados foram limpos.");
            _automationPanel.RefreshLiveTelemetryOnly();
        };

        // M4 Challenges
        _automationPanel.LoadAutomationChallengeRequested += (chId, includeRef) =>
        {
            _m3Project = AutomationChallengeLibrary.CreateStarterProject(chId, _m3Catalog, includeReferenceStrategy: includeRef);
            _m3Editor.ReplaceProject(_m3Project);
            _m3SelectedEquipId = _m3Project.Equipments.FirstOrDefault(e => e.CatalogId.Contains("plc"))?.Id.Value
                ?? _m3Project.Equipments.FirstOrDefault()?.Id.Value;
            SwitchWorkspaceMode(WorkspaceMode.M3Test);
            _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine);
            _automationPanel.SetPanelStatus($"Desafio {AutomationChallengeLibrary.GetDefinition(chId).Code} carregado{(includeRef ? " (+ Estratégia Ref.)" : "")}.");
        };
        _automationPanel.EvaluateAutomationChallengeRequested += chId =>
        {
            AutomationChallengeResult res = AutomationChallengeLibrary.Evaluate(chId, _m3Project, _m3Catalog);
            _automationPanel.ShowM4ChallengeEvaluation(res);
            _automationPanel.SetPanelStatus(res.SummaryPt);
        };
    }

    private IReadOnlyList<ProgramCompileDiagnostic> GetActiveCompileDiags()
    {
        if (_m4Compiled is null) return [];
        return _m4Compiled.ControllerDiagnostics.Values.SelectMany(d => d).ToList();
    }

    private static Dictionary<string, string> BuildAutoPlaceholderMapForProject(IndustrialProject proj, IndustrialCatalog cat)
    {
        Dictionary<string, string> map = new(StringComparer.Ordinal);
        List<ProjectEquipment> tanks = proj.Equipments.Where(e => cat.TryGetItem(e.CatalogId, out var c) && c.PhysicalRole == PhysicalEquipmentRole.Tank).ToList();
        List<ProjectEquipment> pumps = proj.Equipments.Where(e => cat.TryGetItem(e.CatalogId, out var c) && c.PhysicalRole == PhysicalEquipmentRole.Pump).ToList();
        List<ProjectEquipment> valves = proj.Equipments.Where(e => cat.TryGetItem(e.CatalogId, out var c) && c.PhysicalRole == PhysicalEquipmentRole.Valve).ToList();
        if (tanks.Count > 0) map["SRC_TANK"] = tanks[0].Id.Value;
        if (tanks.Count > 1) map["DST_TANK"] = tanks[1].Id.Value;
        else if (tanks.Count == 1) map["DST_TANK"] = tanks[0].Id.Value;
        if (pumps.Count > 0) { map["PUMP"] = pumps[0].Id.Value; map["PUMP_A"] = pumps[0].Id.Value; }
        if (pumps.Count > 1) map["PUMP_B"] = pumps[1].Id.Value;
        if (valves.Count > 0)
        {
            map["VALVE"] = valves[0].Id.Value;
            map["SENSOR_TAG"] = $"{valves[0].Id.Value}.flow_m3h";
        }
        else if (tanks.Count > 0)
        {
            map["SENSOR_TAG"] = $"{tanks[0].Id.Value}.fill_pct";
        }
        return map;
    }

    private void OnLoadAutomatedShowcaseProject()
    {
        _m3Project = AutomationBenchmarkFactory.CreateAutomatedShowcaseProject(_m3Catalog);
        _m3Editor.ReplaceProject(_m3Project);
        _m3SelectedEquipId = _m3Project.Equipments.FirstOrDefault(e => e.CatalogId.Contains("plc"))?.Id.Value;
        SwitchWorkspaceMode(WorkspaceMode.M3Build);
        RebuildM3Scene(resetCamera: true);
        _workspaceUi.SetStatusMessage("Estação Automatizada M4 (CLP VC-300 + FBD) carregada.");
    }

    private bool ProjectHasControllers() =>
        _m3Project.Equipments.Any(e => _m3Catalog.TryGetItem(e.CatalogId, out CatalogItemDefinition c) && c.PhysicalRole == PhysicalEquipmentRole.Controller);

    private bool TryCompileM4OrM3TestMode()
    {
        Stopwatch sw = Stopwatch.StartNew();
        _m4SimAccumulatorSec = 0.0;
        _m4HmiUiTimerSec = 0.0;

        if (ProjectHasControllers())
        {
            _m4Compiled = ProjectToAutomationCompiler.CompileAll(_m3Project, _m3Catalog, seed: 20261127UL, tickDtSeconds: 0.5);
            _m3Compiled = _m4Compiled.HydraulicCompilation;
            _m4Engine = _m4Compiled.AutomationEngine;
        }
        else
        {
            _m4Compiled = null;
            _m4Engine = null;
            _m3Compiled = ProjectToHydraulicCompiler.Compile(_m3Project, _m3Catalog, seed: 20261127UL, tickDtSeconds: 0.5);
        }

        sw.Stop();
        _m3CompileMs = sw.Elapsed.TotalMilliseconds;
        return _m3Compiled is not null && _m3Compiled.Succeeded && _m3Compiled.Engine is not null;
    }

    private void ExecuteM4OrM3SingleTickAndSync(bool updateFullDerivedUi)
    {
        if (_m3Compiled?.Engine is null) return;
        Stopwatch sw = Stopwatch.StartNew();
        if (_m4Engine is not null)
        {
            _m4Engine.StepCoSimulationTick();
            _m3LatestHydResults = _m4Engine.LatestHydraulicResults;
        }
        else
        {
            _m3LatestHydResults = _m3Compiled.Engine.StepOneTick();
        }
        sw.Stop();
        _lastPhysicsTickMs = sw.Elapsed.TotalMilliseconds;
        _lastStateDriverMs = _lastPhysicsTickMs;
        _lastVisualSyncMs = _hybridRenderer.SyncCompiledProjectHydraulicsToVisuals(_m3Project, _m3Compiled, _m3LatestHydResults);
        RefreshM3UiAndDerivedViews(isLiveTick: !updateFullDerivedUi);
        if (_automationPanel is not null && _automationPanel.IsPanelVisible)
        {
            _automationPanel.RefreshLiveTelemetryOnly();
        }
    }

    private bool ProcessM4CoSimulationFrame(double delta)
    {
        if (_m4Engine is null || _m3Compiled?.Engine is null) return false;
        if (_m3Compiled.Engine.IsPaused || delta <= 0.0) return true;

        double clamped = Math.Min(delta, 0.25);
        _m4SimAccumulatorSec += clamped * _m3Compiled.Engine.SpeedMultiplier;
        double fixedDt = _m3Compiled.Engine.Clock.TickDurationSeconds;

        int ticksRun = 0;
        Stopwatch sw = Stopwatch.StartNew();
        while (_m4SimAccumulatorSec + 1e-12 >= fixedDt && ticksRun < 4)
        {
            _m4SimAccumulatorSec = Math.Max(0.0, _m4SimAccumulatorSec - fixedDt);
            _m4Engine.StepCoSimulationTick();
            ticksRun++;
        }
        if (ticksRun == 4 && _m4SimAccumulatorSec > fixedDt * 2.0) _m4SimAccumulatorSec = fixedDt;
        sw.Stop();

        if (ticksRun > 0)
        {
            _m3LatestHydResults = _m4Engine.LatestHydraulicResults;
            _lastPhysicsTickMs = sw.Elapsed.TotalMilliseconds / ticksRun;
            _lastStateDriverMs = _lastPhysicsTickMs;
            _lastVisualSyncMs = _hybridRenderer.SyncCompiledProjectHydraulicsToVisuals(_m3Project, _m3Compiled, _m3LatestHydResults);

            _profFrameSolverMs += sw.Elapsed.TotalMilliseconds;
            _profFrameVisualSyncMs += _lastVisualSyncMs;
            if (_benchMode && _benchWarmupDone)
            {
                _benchStateDriverSamplesMs.Add(_lastPhysicsTickMs);
                _benchVisualSyncSamplesMs.Add(_lastVisualSyncMs);
                _profSolverSamples.Add(sw.Elapsed.TotalMilliseconds);
                _profVisualSyncSamples.Add(_lastVisualSyncMs);
            }

            RefreshM3UiAndDerivedViews(isLiveTick: true);
        }

        _m4HmiUiTimerSec += delta;
        if (_automationPanel is not null && _automationPanel.IsPanelVisible && _m4HmiUiTimerSec >= 0.35)
        {
            _m4HmiUiTimerSec = 0.0;
            _automationPanel.RefreshLiveTelemetryOnly();
        }

        return true;
    }

    private void StartM4IntegratedBenchmark()
    {
        _m3Project = AutomationBenchmarkFactory.CreateIntegratedAutomatedScaleProject(_m3Catalog, _benchM4Equipments);
        _m3Editor.ReplaceProject(_m3Project);
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        ConfigureBenchmarkCamera();
        int plcs = _m4Engine?.Controllers.Count ?? 0;
        int sigs = _m4Engine?.Registry.Count ?? 0;
        GD.Print($"M4_BENCH_START eq={_m3Project.Equipments.Count} conn={_m3Project.Connections.Count} plcs={plcs} sigs={sigs} compileMs={_m3CompileMs:F1} qual={_activeQuality}");
    }

    // ==================== AUTOMATED M4 VISUAL QA CAPTURES & VIDEO FRAMES ====================

    private async Task RunM4VisualQaCapturesAsync(string outDir)
    {
        string wsRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.Combine(wsRoot, "reports", "visual_qa_m4")
            : (Path.IsPathRooted(outDir) ? outDir : Path.GetFullPath(Path.Combine(wsRoot, outDir)));
        Directory.CreateDirectory(targetDir);

        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        _workspaceUi.SetLanguage(UiLanguage.PtBr);
        _automationPanel.SetLanguage(UiLanguage.PtBr);
        _ui.SetUiVisible(false);
        _workspaceUi.SetUiVisible(true);

        // 1. Catalog showing new Virtual PLCs (VC-100, VC-300, VC-500) + 3D automated station with PLC panel
        OnLoadAutomatedShowcaseProject();
        _workspaceUi.SelectLeftTab(0);
        _workspaceUi.SelectRightTab(0);
        _cameraController.SetCustomPose(new Vector3(1.5f, 1.4f, 1.2f), 32.0f, 26.0f, 26.0f, true);
        await SavePngAsync(targetDir, "m4_01_plc_station_3d_catalog.png");

        // 2. Enter Test Mode with live PLC + ISC co-simulation running (3D view + Flow overlay)
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);
        for (int i = 0; i < 20; i++) ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
        _dataOverlay = HydraulicVisualOverlayMode.Flow;
        _hybridRenderer.SetDataOverlayMode(_dataOverlay);
        _hybridRenderer.SyncCompiledProjectHydraulicsToVisuals(_m3Project, _m3Compiled, _m3LatestHydResults);
        RefreshM3UiAndDerivedViews(isLiveTick: false);
        await SavePngAsync(targetDir, "m4_02_automated_3d_live_flow.png");

        // 3. Visual FBD Editor with active sequenced transfer program & Online Monitoring (PT-BR)
        _dataOverlay = HydraulicVisualOverlayMode.None;
        _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine);
        _automationPanel.SelectMainTab(0);
        _automationPanel.SetPanelVisible(true);
        await SavePngAsync(targetDir, "m4_03_fbd_editor_online_monitor_ptbr.png");

        // 4. Online Monitoring mid-TON timer (active elapsed time ET advancing!)
        _m3Project = AutomationChallengeLibrary.CreateStarterProject(AutomationChallengeId.A03_SequencingWithTimer, _m3Catalog, includeReferenceStrategy: true);
        _m3Editor.ReplaceProject(_m3Project);
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);
        ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
        ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false); // 1.0s into 2.0s TON timer!
        _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine);
        _automationPanel.SelectMainTab(0);
        _automationPanel.SetPanelVisible(true);
        await SavePngAsync(targetDir, "m4_04_online_monitor_ton_timer_active.png");

        // 5. FBD Compiler Error Diagnostics (deliberate combinational cycle + unknown tag -> previous program preserved!)
        string errCtrlId = _m4Engine!.Controllers[0].ControllerId;
        string origProgId = _m3Project.FindProgramForController(errCtrlId)?.ProgramId ?? $"prog.{errCtrlId}";
        FbdProgramDefinition broken = new(origProgId, "Teste Erro Compilação", boundControllerId: errCtrlId);
        TransactionalFbdEditor badEd = new(broken);
        string b1 = badEd.Execute(new AddFbdBlockCommand(FbdBlockKind.And, new Vec2D(60, 60), "AND_CICLO")).AffectedId!;
        string b2 = badEd.Execute(new AddFbdBlockCommand(FbdBlockKind.Not, new Vec2D(260, 60), "NOT_CICLO")).AffectedId!;
        string b3 = badEd.Execute(new AddFbdBlockCommand(FbdBlockKind.TagRead, new Vec2D(60, 210), "TAG_INEXISTENTE", new FbdBlockParameters(TagId: "eq.999.inexistente"))).AffectedId!;
        badEd.Execute(new AddFbdWireCommand(b1, "OUT", b2, "IN"));
        badEd.Execute(new AddFbdWireCommand(b2, "OUT", b1, "IN1"));
        FbdCompileResult badRes = FbdProgramCompiler.Compile(broken, _m4Engine.Registry, _m4Engine.Controllers[0].Hardware);
        _m3Project.AddOrReplaceProgram(broken);
        _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine, compileDiags: badRes.Diagnostics);
        _automationPanel.SetPanelStatus("✗ Compilação bloqueada (ciclo combinacional + tag desconhecida) — programa anterior em execução preservado!");
        await SavePngAsync(targetDir, "m4_05_fbd_compiler_diagnostics_error.png");

        // 6. PID Discrete Closed-Loop Control (STR-05 on Showcase Plant which has Tank + Pump + Valve + PLC!) in FBD Editor
        OnLoadAutomatedShowcaseProject();
        string plc06 = _m3Project.Equipments.First(e => _m3Catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Controller).Id.Value;
        FbdProgramTemplate pidTpl = AutomationStrategyLibrary.CreateTemplate(AssistedStrategyId.PressureOrFlowPidControl, setpoint: 65.0);
        var pidInst = AutomationStrategyLibrary.InstantiateTemplateWithRemapping(pidTpl, _m3Project, plc06, BuildAutoPlaceholderMapForProject(_m3Project, _m3Catalog));
        if (pidInst.Succeeded && pidInst.Program is not null) _m3Project.AddOrReplaceProgram(pidInst.Program);
        _m3Editor.ReplaceProject(_m3Project);
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);
        for (int i = 0; i < 30; i++) ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
        _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine);
        _automationPanel.SelectMainTab(0);
        await SavePngAsync(targetDir, "m4_06_pid_closed_loop_fbd_online.png");

        // 7. ISA-101 High-Performance HMI (Process overview, live Trends, Controllers, Manual/Auto)
        _automationPanel.SelectMainTab(1);
        _automationPanel.RefreshLiveTelemetryOnly();
        await SavePngAsync(targetDir, "m4_07_hmi_isa101_trends_and_overview.png");

        // 8. HMI Alarms & STOP/Manual Arbitration (PLC STOPPED -> PLC_STOPPED alarm + Valve/Pump in MANUAL)
        VirtualControllerRuntime ctrl0 = _m4Engine!.Controllers[0];
        ctrl0.RunState = PlcRunState.Stop;
        ProjectEquipment? valveEq = _m3Project.Equipments.FirstOrDefault(e => _m3Catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Valve);
        if (valveEq is not null)
        {
            _m4Engine.SetEquipmentMode(valveEq.Id.Value, ControlOperationMode.Manual);
            _m4Engine.SetManualCommand($"{valveEq.Id.Value}.cmd_open", SignalValue.FromReal(0.25));
        }
        else
        {
            ProjectEquipment? pumpEq = _m3Project.Equipments.FirstOrDefault(e => _m3Catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Pump);
            if (pumpEq is not null)
            {
                _m4Engine.SetEquipmentMode(pumpEq.Id.Value, ControlOperationMode.Manual);
                _m4Engine.SetManualCommand($"{pumpEq.Id.Value}.cmd_run", SignalValue.FromBool(false));
            }
        }
        for (int i = 0; i < 3; i++) ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
        _automationPanel.RefreshLiveTelemetryOnly();
        await SavePngAsync(targetDir, "m4_08_hmi_alarms_and_manual_override.png");

        // 9. Virtual Commissioning Mode with explicit warning banner & forced sensor value
        ctrl0.RunState = PlcRunState.Run;
        _m4Engine.SetCommissioningMode(true);
        string tkId = _m3Project.Equipments.First(e => _m3Catalog.GetRequired(e.CatalogId).PhysicalRole == PhysicalEquipmentRole.Tank).Id.Value;
        _m4Engine.ForceSignalInCommissioning($"{tkId}.fill_pct", SignalValue.FromReal(95.0, AutoSignalQuality.ForcedTest));
        for (int i = 0; i < 3; i++) ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
        _automationPanel.RefreshLiveTelemetryOnly();
        await SavePngAsync(targetDir, "m4_09_commissioning_forced_signal_banner.png");
        _m4Engine.SetCommissioningMode(false);

        // 10. Multi-Unit Concurrent PLCs (Challenge A07: 2 Hz + 5 Hz) in HMI & Evaluated
        _m3Project = AutomationChallengeLibrary.CreateStarterProject(AutomationChallengeId.A07_MultiUnitConcurrentPlcs, _m3Catalog, includeReferenceStrategy: true);
        _m3Editor.ReplaceProject(_m3Project);
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);
        for (int i = 0; i < 25; i++) ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
        _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine);
        _automationPanel.SelectMainTab(1);
        await SavePngAsync(targetDir, "m4_10_multi_unit_concurrent_plcs_hmi.png");

        // 11. M4 Automation Challenge A07 Evaluated (ALL PASS!)
        _automationPanel.SelectMainTab(2);
        _automationPanel.SelectM4ChallengeInUi(AutomationChallengeId.A07_MultiUnitConcurrentPlcs);
        AutomationChallengeResult a07Eval = AutomationChallengeLibrary.Evaluate(AutomationChallengeId.A07_MultiUnitConcurrentPlcs, _m3Project, _m3Catalog);
        _automationPanel.ShowM4ChallengeEvaluation(a07Eval);
        await SavePngAsync(targetDir, "m4_11_challenge_a07_evaluated_pass.png");

        // 12. English Localization of FBD Editor & HMI
        _workspaceUi.SetLanguage(UiLanguage.En);
        _automationPanel.SetLanguage(UiLanguage.En);
        _automationPanel.SelectMainTab(0);
        await SavePngAsync(targetDir, "m4_12_fbd_editor_localized_en.png");

        _automationPanel.SetPanelVisible(false);
        GD.Print("M4_VISUAL_QA_CAPTURE=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    /// <summary>
    /// Captures a real automated operation video sequence:
    /// 3D Plant with PLC -> FBD Logic & Online Monitor -> Live ISA-101 HMI Trends -> 3D Physical Tank Fill & Flow!
    /// </summary>
    private async Task RunM4AutoVideoFramesAsync(string outDir)
    {
        string wsRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.Combine(wsRoot, "reports", "visual_qa_m4", "video_frames")
            : (Path.IsPathRooted(outDir) ? outDir : Path.GetFullPath(Path.Combine(wsRoot, outDir)));
        Directory.CreateDirectory(targetDir);

        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        _workspaceUi.SetLanguage(UiLanguage.PtBr);
        _automationPanel.SetLanguage(UiLanguage.PtBr);
        _ui.SetUiVisible(false);
        _workspaceUi.SetUiVisible(true);

        OnLoadAutomatedShowcaseProject();
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);

        int frameIdx = 0;
        async Task CaptureSegment(int frames, float yawStart, float yawEnd, float dist, bool stepPhysics)
        {
            for (int f = 0; f < frames; f++)
            {
                float t = frames > 1 ? f / (float)(frames - 1) : 0.0f;
                _cameraController.SetCustomPose(new Vector3(1.2f, 1.4f, 0.8f), Mathf.Lerp(yawStart, yawEnd, t), 28.0f, dist, immediate: true);
                _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: false);
                _hybridRenderer.UpdateAnimations(1.0 / 24.0, true);
                if (stepPhysics)
                {
                    ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
                    if (_automationPanel.IsPanelVisible) _automationPanel.RefreshLiveTelemetryOnly();
                }
                await WaitFrames(2);
                GetViewport().GetTexture().GetImage().SavePng(Path.Combine(targetDir, $"frame_{frameIdx++:0000}.png"));
            }
        }

        // Segment 1: 3D Automated Plant + VC-300 PLC starting up (TON timer delay -> valve opens -> pump starts)
        _automationPanel.SetPanelVisible(false);
        await CaptureSegment(22, 24.0f, 32.0f, 24.0f, stepPhysics: true);

        // Segment 2: FBD Editor Online Monitoring live values
        _automationPanel.BindContext(_m3Project, _m3Catalog, _m4Engine);
        _automationPanel.SelectMainTab(0);
        _automationPanel.SetPanelVisible(true);
        await CaptureSegment(22, 32.0f, 34.0f, 24.0f, stepPhysics: true);

        // Segment 3: ISA-101 HMI Trends & Supervision live
        _automationPanel.SelectMainTab(1);
        await CaptureSegment(24, 34.0f, 36.0f, 24.0f, stepPhysics: true);

        // Segment 4: Back to 3D with Flow Overlay showing physical tank fill change driven by PLC!
        _automationPanel.SetPanelVisible(false);
        _dataOverlay = HydraulicVisualOverlayMode.Flow;
        _hybridRenderer.SetDataOverlayMode(_dataOverlay);
        await CaptureSegment(24, 36.0f, 44.0f, 22.0f, stepPhysics: true);

        GD.Print($"M4_AUTO_VIDEO_FRAMES=PASS ({frameIdx} frames -> {targetDir})");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }
}
