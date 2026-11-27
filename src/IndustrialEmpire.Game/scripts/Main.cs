using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Automation;
using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Game;

/// <summary>
/// Main entry controller for Industrial Empire (M0 + M1.1 AIR + M2 Industrial Simulation Core 0.3.0):
/// - M0: Preserves deterministic headless smoke mode (-- --smoke) identically.
/// - M1.1: Preserves AIR Hybrid Visual Demo (-- --m11-capture, -- --m11-flyover-frames, -- --m11-bench).
/// - M2: Live ISC Hydraulic Simulation (H01-H12 + Live S1/S2/S3) integrated with AIR visuals,
///   localized operational HUD, snapshot Save/Load, Visual QA (-- --m2-capture), and integrated
///   graphical+physical benchmarks (-- --m2-bench).
/// </summary>
public partial class Main : Control
{
    private SimulationWorkspaceService _workspace = null!;
    private PilotMaterialLibrary _materials = null!;
    private HybridWorldRenderer _hybridRenderer = null!;
    private Node3D _worldRoot = null!;
    private Node3D? _activeWorldNode;
    private DirectionalLight3D _sunLight = null!;
    private WorldEnvironment _worldEnv = null!;
    private PilotCameraController _cameraController = null!;
    private PilotUiController _ui = null!;

    // M2 Live Physics State
    private bool _physicsMode = true;
    private HydraulicScenarioId _activeHydScenario = HydraulicScenarioId.H04_PumpSystemCurve;
    private HydraulicScenarioBundle? _hydBundle;
    private IReadOnlyDictionary<string, HydraulicStepResult> _latestHydResults = new Dictionary<string, HydraulicStepResult>();
    private HydraulicVisualOverlayMode _dataOverlay = HydraulicVisualOverlayMode.None;
    private readonly List<(double TimeS, double FlowM3h, double PressBar, double LevelPct, double PowerKw)> _hydHistory = new();
    private double _lastPhysicsTickMs;
    private readonly HydraulicJsonStateStore _hydStore = new();
    private string _quickSavePath = "";

    // M1.1 Demo State (preserved)
    private ScalabilityScenarioId _activeScenario = ScalabilityScenarioId.S1;
    private ScalabilityRenderMode _activeRenderMode = ScalabilityRenderMode.AirHybridInstanced;
    private GraphicsQualityPreset _activeQuality = GraphicsQualityPreset.Medium;
    private int _activeSectorIndex;
    private bool _lodDebugOverlay;
    private bool _demoAnimationEnabled = true;
    private bool _scaleFigureVisible = true;
    private bool _stateStressEnabled;
    private double _stateUpdateRateFraction = 0.25;
    private double _stateUpdateIntervalSec = 0.5;
    private double _stateUpdateTimer;
    private double _lodEvalTimer;
    private double _telemetryTimer;
    private double _loadTimeMs;
    private double _lastStateDriverMs;
    private double _lastVisualSyncMs;
    private SimultaneousEquipmentStateDriver? _stateDriver;
    private readonly List<int> _changedStateIndices = new();

    // Benchmark state (supports both M1.1 --m11-bench and M2 --m2-bench!)
    private bool _benchMode;
    private bool _benchM2PhysicsMode;
    private bool _benchWarmupDone;
    private double _benchWarmupSec = 5.0;
    private double _benchDurationSec = 60.0;
    private double _benchElapsed;
    private string _benchOutPath = "";
    private string _benchCameraMode = "sweep";
    private bool _benchSelectEquip;
    private readonly List<double> _benchFrameTimesMs = new();
    private readonly List<double> _benchStateDriverSamplesMs = new();
    private readonly List<double> _benchVisualSyncSamplesMs = new();
    private double _benchPeakStaticRamMb;
    private double _benchPeakVideoMemMb;
    private int _benchDrawCallsSample;
    private int _benchPrimitivesSample;
    private int _benchObjectsVisibleSample;

    public override void _Ready()
    {
        Stopwatch swLoad = Stopwatch.StartNew();
        string[] userArgs = OS.GetCmdlineUserArgs();

        bool smokeMode = false;
        bool captureM11Mode = false;
        bool captureM2Mode = false;
        bool captureM3Mode = false;
        bool m3VideoFramesMode = false;
        bool captureM4Mode = false;
        bool m4VideoFramesMode = false;
        bool flyoverMode = false;
        string outDir = "";
        ulong seed = M0FixtureFactory.DefaultSeed;
        int ticks = 120;
        string? expectedDigest = null;

        for (int i = 0; i < userArgs.Length; i++)
        {
            switch (userArgs[i])
            {
                case "--smoke":
                    smokeMode = true;
                    break;
                case "--seed" when i + 1 < userArgs.Length:
                    seed = ulong.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--ticks" when i + 1 < userArgs.Length:
                    ticks = int.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--expected-digest" when i + 1 < userArgs.Length:
                    expectedDigest = userArgs[++i].Trim();
                    break;
                case "--m11-capture":
                    captureM11Mode = true;
                    _physicsMode = false;
                    _workspaceMode = WorkspaceMode.M11Demo;
                    break;
                case "--m2-capture":
                    captureM2Mode = true;
                    _physicsMode = true;
                    _workspaceMode = WorkspaceMode.M2Scenarios;
                    break;
                case "--m3-capture":
                    captureM3Mode = true;
                    _workspaceMode = WorkspaceMode.M3Build;
                    break;
                case "--m3-build-video-frames":
                    m3VideoFramesMode = true;
                    _workspaceMode = WorkspaceMode.M3Build;
                    break;
                case "--m3-bench":
                    _benchMode = true;
                    _benchM3Mode = true;
                    _benchM2PhysicsMode = false;
                    _workspaceMode = WorkspaceMode.M3Test;
                    break;
                case "--m3-equipments" when i + 1 < userArgs.Length:
                    _benchM3Equipments = int.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--m4-capture":
                    captureM4Mode = true;
                    _workspaceMode = WorkspaceMode.M3Build;
                    break;
                case "--m4-auto-video-frames":
                    m4VideoFramesMode = true;
                    _workspaceMode = WorkspaceMode.M3Build;
                    break;
                case "--m4-bench":
                    _benchMode = true;
                    _benchM3Mode = true;
                    _benchM4Mode = true;
                    _benchM2PhysicsMode = false;
                    _workspaceMode = WorkspaceMode.M3Test;
                    break;
                case "--m4-equipments" when i + 1 < userArgs.Length:
                    _benchM4Equipments = int.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--m11-flyover-frames":
                    flyoverMode = true;
                    _physicsMode = false;
                    _workspaceMode = WorkspaceMode.M11Demo;
                    break;
                case "--out-dir" when i + 1 < userArgs.Length:
                    outDir = userArgs[++i];
                    break;
                case "--m11-bench":
                    _benchMode = true;
                    _benchM2PhysicsMode = false;
                    _physicsMode = false;
                    _workspaceMode = WorkspaceMode.M11Demo;
                    break;
                case "--m2-bench":
                    _benchMode = true;
                    _benchM2PhysicsMode = true;
                    _physicsMode = true;
                    _workspaceMode = WorkspaceMode.M2Scenarios;
                    break;
                case "--scenario" when i + 1 < userArgs.Length:
                    string rawScen = userArgs[++i];
                    _activeScenario = ParseScenario(rawScen);
                    _activeHydScenario = ParseHydraulicScenario(rawScen);
                    break;
                case "--render-mode" when i + 1 < userArgs.Length:
                    _activeRenderMode = ParseRenderMode(userArgs[++i]);
                    break;
                case "--quality" when i + 1 < userArgs.Length:
                    _activeQuality = ParseQuality(userArgs[++i]);
                    break;
                case "--camera-mode" when i + 1 < userArgs.Length:
                    _benchCameraMode = userArgs[++i].Trim().ToLowerInvariant();
                    break;
                case "--state-rate" when i + 1 < userArgs.Length:
                    _stateUpdateRateFraction = double.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    _stateStressEnabled = _stateUpdateRateFraction > 0.0;
                    break;
                case "--select-equip":
                    _benchSelectEquip = true;
                    break;
                case "--warmup-sec" when i + 1 < userArgs.Length:
                    _benchWarmupSec = double.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--duration-sec" when i + 1 < userArgs.Length:
                    _benchDurationSec = double.Parse(userArgs[++i], CultureInfo.InvariantCulture);
                    break;
                case "--out" when i + 1 < userArgs.Length:
                    _benchOutPath = userArgs[++i];
                    break;
            }
        }

        _workspace = SimulationWorkspaceService.CreateDefaultM0Workspace(seed);

        if (smokeMode)
        {
            RunHeadlessSmoke(ticks, expectedDigest);
            return;
        }

        _workspace.Execute(new StepSimulationCommand(120));
        _quickSavePath = Path.Combine(OS.GetUserDataDir(), "m2_quicksave.json");

        InitializeWorld();
        InitializeM3Workspace();
        InitializeM4Automation();

        if (_benchM4Mode)
        {
            StartM4IntegratedBenchmark();
            swLoad.Stop();
            _loadTimeMs = swLoad.Elapsed.TotalMilliseconds;
            return;
        }
        else if (_benchM3Mode)
        {
            StartM3IntegratedBenchmark();
            swLoad.Stop();
            _loadTimeMs = swLoad.Elapsed.TotalMilliseconds;
            return;
        }
        else if (captureM4Mode)
        {
            _ = RunM4VisualQaCapturesAsync(outDir);
            return;
        }
        else if (m4VideoFramesMode)
        {
            _ = RunM4AutoVideoFramesAsync(outDir);
            return;
        }
        else if (captureM3Mode)
        {
            _ = RunM3VisualQaCapturesAsync(outDir);
            return;
        }
        else if (m3VideoFramesMode)
        {
            _ = RunM3BuildVideoFramesAsync(outDir);
            return;
        }
        else if (IsM3WorkspaceActive)
        {
            SwitchWorkspaceMode(WorkspaceMode.M3Build);
            RebuildM3Scene(resetCamera: true);
        }
        else if (_physicsMode)
        {
            _workspaceUi.SetUiVisible(false);
            _ui.SetUiVisible(true);
            LoadHydraulicScenario(_activeHydScenario);
        }
        else
        {
            _workspaceUi.SetUiVisible(false);
            _ui.SetUiVisible(true);
            LoadDemoScenario(_activeScenario, _activeRenderMode, _lodDebugOverlay);
        }
        ApplyGraphicsPreset(_activeQuality);

        swLoad.Stop();
        _loadTimeMs = swLoad.Elapsed.TotalMilliseconds;

        if (_benchMode)
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            _ui.SetUiVisible(true);
            _ui.SetDiagnosticsVisible(true);
            ConfigureBenchmarkCamera();
            if (_benchSelectEquip && _hybridRenderer.CurrentManifest?.Equipments.Count > 2)
            {
                _hybridRenderer.SelectEquipmentByIndex(2, _cameraController.Camera);
            }
            string tag = _benchM2PhysicsMode ? "M2_BENCH_START" : "M11_BENCH_START";
            GD.Print($"{tag} scen={(_benchM2PhysicsMode ? _activeHydScenario.ToString() : _activeScenario.ToString())} mode={_activeRenderMode} qual={_activeQuality} cam={_benchCameraMode} loadMs={_loadTimeMs:F1}");
            return;
        }

        if (captureM2Mode)
        {
            _ = RunM2VisualQaCapturesAsync(outDir);
            return;
        }

        if (captureM11Mode)
        {
            _ = RunM11VisualQaCapturesAsync(outDir);
            return;
        }

        if (flyoverMode)
        {
            _ = RunFlyoverCaptureAsync(outDir);
        }
    }

    private void InitializeWorld()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _materials = new PilotMaterialLibrary();
        _hybridRenderer = new HybridWorldRenderer(_materials);

        _worldRoot = new Node3D { Name = "PilotWorld3D" };
        AddChild(_worldRoot);

        _worldEnv = new WorldEnvironment { Name = "PilotEnvironment", Environment = new Godot.Environment() };
        _worldRoot.AddChild(_worldEnv);

        _sunLight = new DirectionalLight3D
        {
            Name = "PrimarySunLight",
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
            DirectionalShadowMaxDistance = 65.0f,
            ShadowBias = 0.04f,
            ShadowNormalBias = 1.4f
        };
        _worldRoot.AddChild(_sunLight);

        _cameraController = new PilotCameraController { Name = "PilotCameraController" };
        _worldRoot.AddChild(_cameraController);

        _ui = new PilotUiController { Name = "PilotUiController" };
        AddChild(_ui);

        // Mode & M2 Physics wiring
        _ui.PhysicsModeToggled += isPhysics =>
        {
            _physicsMode = isPhysics;
            if (_physicsMode) LoadHydraulicScenario(_activeHydScenario);
            else LoadDemoScenario(_activeScenario, _activeRenderMode, _lodDebugOverlay);
        };
        _ui.HydraulicScenarioSelected += LoadHydraulicScenario;
        _ui.SimPausedToggled += paused =>
        {
            _hydBundle?.Engine.SetPaused(paused);
            SyncUiHeader();
        };
        _ui.SimSingleStepRequested += () =>
        {
            if (_hydBundle is null) return;
            _hydBundle.Engine.SetPaused(true);
            ExecutePhysicsTickAndSync();
            SyncUiHeader();
        };
        _ui.SimSpeedSelected += speed =>
        {
            _hydBundle?.Engine.SetSpeedMultiplier(speed);
            SyncUiHeader();
        };
        _ui.SimResetRequested += () =>
        {
            if (_hydBundle is null) return;
            _hydBundle.Engine.ResetAllNetworks();
            _hydHistory.Clear();
            ExecutePhysicsTickAndSync();
            _ui.SetStatusToast("Scenario Reset");
            SyncUiHeader();
        };
        _ui.SimSaveRequested += OnSaveHydraulicSnapshot;
        _ui.SimLoadRequested += OnLoadHydraulicSnapshot;
        _ui.DataOverlaySelected += ov =>
        {
            _dataOverlay = ov;
            _hybridRenderer.SetDataOverlayMode(ov);
            if (_hydBundle is not null && _latestHydResults.Count > 0)
            {
                _hybridRenderer.SyncHydraulicsToVisuals(_hydBundle, _latestHydResults);
            }
            SyncUiHeader();
        };

        // Operational Controls wiring
        _ui.TogglePrimaryPumpRequested += OnTogglePump;
        _ui.TogglePrimaryPumpPowerRequested += OnTogglePumpPower;
        _ui.PumpSpeedChanged += OnPumpSpeedChanged;
        _ui.ValveOpeningChanged += OnValveOpeningChanged;
        _ui.DemandFractionChanged += OnDemandChanged;
        _ui.ToggleFaultRequested += OnToggleFault;

        // M1.1 Demo & Camera wiring (preserved)
        _ui.ScenarioSelected += scen => LoadDemoScenario(scen, _activeRenderMode, _lodDebugOverlay);
        _ui.RenderModeSelected += mode =>
        {
            if (_physicsMode) { _activeRenderMode = mode; LoadHydraulicScenario(_activeHydScenario); }
            else LoadDemoScenario(_activeScenario, mode, _lodDebugOverlay);
        };
        _ui.QualitySelected += ApplyGraphicsPreset;
        _ui.CameraQuickViewRequested += OnQuickView;
        _ui.SectorStepRequested += OnSectorStep;
        _ui.ScaleFigureToggled += v => { _scaleFigureVisible = v; _hybridRenderer.SetScaleFigureVisible(v); };
        _ui.DemoAnimToggled += v => _demoAnimationEnabled = v;
        _ui.LodOverlayToggled += v =>
        {
            _lodDebugOverlay = v;
            if (_physicsMode) LoadHydraulicScenario(_activeHydScenario);
            else LoadDemoScenario(_activeScenario, _activeRenderMode, _lodDebugOverlay);
        };
        _ui.StateStressToggled += v => { _stateStressEnabled = v; if (v && _stateUpdateRateFraction <= 0.0) _stateUpdateRateFraction = 0.25; };
        _ui.StepCoreRequested += () =>
        {
            _workspace.Execute(new StepSimulationCommand(10));
            _ui.UpdateCoreSummary(_workspace.GetSummary());
        };
        _ui.UpdateCoreSummary(_workspace.GetSummary());
    }

    private void LoadHydraulicScenario(HydraulicScenarioId scenarioId)
    {
        _physicsMode = true;
        _activeHydScenario = scenarioId;
        _activeSectorIndex = 0;
        _hydHistory.Clear();
        _ui.SetStatusToast("");

        if (_activeWorldNode is not null)
        {
            _activeWorldNode.QueueFree();
            _worldRoot.RemoveChild(_activeWorldNode);
            _activeWorldNode = null;
        }

        _hydBundle = HydraulicScenarioLibrary.CreateScenario(scenarioId, HydraulicScenarioLibrary.DefaultSeed, tickDtSeconds: 0.5);
        ScalabilityScenarioManifest manifest = _hydBundle.VisualManifest;
        _activeScenario = manifest.ScenarioId;

        _cameraController.ConfigureBoundsForWorld((float)manifest.WorldSpanX, (float)manifest.WorldSpanZ);
        FocusOnScenarioDefaultCamera(manifest, immediate: true);

        _hybridRenderer.SetQualityLodBias(_activeQuality);
        _hybridRenderer.SetPhysicsVisualMode(true);
        _hybridRenderer.SetDataOverlayMode(_dataOverlay);
        _activeWorldNode = _hybridRenderer.BuildWorld(manifest, ScalabilityRenderMode.AirHybridInstanced, _lodDebugOverlay, _cameraController.Camera);
        _worldRoot.AddChild(_activeWorldNode);
        _hybridRenderer.SetScaleFigureVisible(_scaleFigureVisible);

        ConfigureEnvironment(_hybridRenderer.ActivePalette, manifest);
        ApplyGraphicsPreset(_activeQuality);

        // Select first pump or tank so inspector shows live physics immediately!
        int defaultPick = -1;
        for (int i = 0; i < manifest.Equipments.Count; i++)
        {
            if (manifest.Equipments[i].Catalog.AssetKey == "pump_centrifugal_skid"
                && _hydBundle.BindingsByEquipmentId.ContainsKey(manifest.Equipments[i].Id.Value))
            {
                defaultPick = i;
                break;
            }
        }
        if (defaultPick < 0 && manifest.Equipments.Count > 0) defaultPick = 0;
        if (defaultPick >= 0) _hybridRenderer.SelectEquipmentByIndex(defaultPick, _cameraController.Camera);

        ExecutePhysicsTickAndSync();
        SyncControlSlidersFromActiveNetwork();
        SyncUiHeader();
    }

    private void LoadDemoScenario(ScalabilityScenarioId scenario, ScalabilityRenderMode mode, bool lodOverlay)
    {
        _physicsMode = false;
        _hydBundle = null;
        _activeScenario = scenario;
        _activeRenderMode = mode;
        _lodDebugOverlay = lodOverlay;
        _activeSectorIndex = 0;

        if (_activeWorldNode is not null)
        {
            _activeWorldNode.QueueFree();
            _worldRoot.RemoveChild(_activeWorldNode);
            _activeWorldNode = null;
        }

        ScalabilityScenarioManifest manifest = ScalabilityScenarioGenerator.Generate(scenario, ScalabilityScenarioGenerator.DefaultScenarioSeed);
        _stateDriver = new SimultaneousEquipmentStateDriver(manifest.Equipments, ScalabilityScenarioGenerator.DefaultScenarioSeed);

        _cameraController.ConfigureBoundsForWorld((float)manifest.WorldSpanX, (float)manifest.WorldSpanZ);
        FocusOnScenarioDefaultCamera(manifest, immediate: true);

        _hybridRenderer.SetQualityLodBias(_activeQuality);
        _hybridRenderer.SetPhysicsVisualMode(false);
        _hybridRenderer.SetDataOverlayMode(HydraulicVisualOverlayMode.None);
        _activeWorldNode = _hybridRenderer.BuildWorld(manifest, mode, lodOverlay, _cameraController.Camera);
        _worldRoot.AddChild(_activeWorldNode);
        _hybridRenderer.SetScaleFigureVisible(_scaleFigureVisible);

        ConfigureEnvironment(_hybridRenderer.ActivePalette, manifest);
        ApplyGraphicsPreset(_activeQuality);
        SyncUiHeader();
    }

    private void ExecutePhysicsTickAndSync()
    {
        if (_hydBundle is null) return;
        Stopwatch sw = Stopwatch.StartNew();
        _latestHydResults = _hydBundle.Engine.StepOneTick();
        sw.Stop();
        _lastPhysicsTickMs = sw.Elapsed.TotalMilliseconds;
        _lastStateDriverMs = _lastPhysicsTickMs;
        _lastVisualSyncMs = _hybridRenderer.SyncHydraulicsToVisuals(_hydBundle, _latestHydResults);
        RecordHistorySample();
        _ui.UpdatePhysicsDisplay(_hydBundle, _latestHydResults, _hydHistory, _lastPhysicsTickMs);
    }

    private void RecordHistorySample()
    {
        if (_hydBundle is null || _latestHydResults.Count == 0) return;
        HydraulicStepResult first = _latestHydResults.Values.First();
        double flow = first.Links.Count > 0 ? Math.Abs(UnitConversions.FlowM3sToM3h(first.Links.MaxBy(l => Math.Abs(l.FlowRateM3s))!.FlowRateM3s)) : 0.0;
        double press = first.Nodes.Count > 0 ? UnitConversions.PaToBar(first.Nodes.Max(n => n.GaugePressurePa)) : 0.0;
        double lvl = first.Tanks.Count > 0 ? first.Tanks[0].FillFraction * 100.0 : 0.0;
        double kw = _latestHydResults.Values.Sum(r => UnitConversions.WattsToKilowatts(r.Audit.TotalElectricalPowerW));
        _hydHistory.Add((_hydBundle.Engine.Clock.ElapsedSeconds, flow, press, lvl, kw));
        if (_hydHistory.Count > 60) _hydHistory.RemoveAt(0);
    }

    private (HydraulicNetworkRuntime? Net, string? PumpId, string? ValveId, string? ConsumerId) ResolveActiveControlTargets()
    {
        if (_hydBundle is null) return (null, null, null, null);
        HydraulicNetworkRuntime? net = null;
        string? pumpId = null;
        string? valveId = null;
        string? consId = null;

        EquipmentEntity? sel = _hybridRenderer.SelectedEquipment;
        if (sel is not null && _hydBundle.BindingsByEquipmentId.TryGetValue(sel.Id.Value, out EquipmentHydraulicBinding? bind))
        {
            _hydBundle.Engine.TryGetNetwork(bind.NetworkId, out net);
            if (net is not null && bind.HydraulicLinkId is not null && net.Definition.TryGetLinkIndex(bind.HydraulicLinkId, out int lIdx))
            {
                if (net.Definition.Links[lIdx].Kind == HydraulicLinkKind.Pump) pumpId = bind.HydraulicLinkId;
                else if (net.Definition.Links[lIdx].Kind == HydraulicLinkKind.Valve && net.Definition.Links[lIdx].Valve!.Kind != ValveKind.Check) valveId = bind.HydraulicLinkId;
            }
            if (net is not null && bind.HydraulicNodeId is not null && net.Definition.TryGetNodeIndex(bind.HydraulicNodeId, out int nIdx))
            {
                if (net.Definition.Nodes[nIdx].Kind == HydraulicNodeKind.Consumer) consId = bind.HydraulicNodeId;
            }
        }

        net ??= _hydBundle.Engine.Networks.FirstOrDefault();
        if (net is not null)
        {
            pumpId ??= net.Definition.Links.FirstOrDefault(l => l.Kind == HydraulicLinkKind.Pump)?.LinkId;
            valveId ??= net.Definition.Links.FirstOrDefault(l => l.Kind == HydraulicLinkKind.Valve && l.Valve!.Kind != ValveKind.Check)?.LinkId;
            consId ??= net.Definition.Nodes.FirstOrDefault(n => n.Kind == HydraulicNodeKind.Consumer)?.NodeId;
        }
        return (net, pumpId, valveId, consId);
    }

    private void SyncControlSlidersFromActiveNetwork()
    {
        (HydraulicNetworkRuntime? net, string? pumpId, string? valveId, string? consId) = ResolveActiveControlTargets();
        if (net is null) return;
        double sp = 1.0, open = 1.0, dem = 0.0;
        if (pumpId is not null && net.Definition.TryGetLinkIndex(pumpId, out int pi)) sp = net.PumpRelativeSpeed[pi];
        if (valveId is not null && net.Definition.TryGetLinkIndex(valveId, out int vi)) open = net.ValveOpening[vi];
        if (consId is not null && net.Definition.TryGetNodeIndex(consId, out int ci)) dem = UnitConversions.FlowM3sToM3h(net.ConsumerRequestedDemandM3s[ci]);
        _ui.SyncControlSliders(sp, open, dem);
    }

    private void OnTogglePump()
    {
        (HydraulicNetworkRuntime? net, string? pumpId, _, _) = ResolveActiveControlTargets();
        if (_hydBundle is null || net is null || pumpId is null) return;
        if (net.Definition.TryGetLinkIndex(pumpId, out int idx))
        {
            bool next = !net.PumpRunning[idx];
            _hydBundle.Engine.EnqueueCommand(net.Definition.NetworkId, pumpId, HydraulicCommandKind.SetPumpRunning, boolValue: next, reason: "UI");
            _ui.SetStatusToast($"{pumpId}: {(next ? "ON" : "OFF")}");
        }
    }

    private void OnTogglePumpPower()
    {
        (HydraulicNetworkRuntime? net, string? pumpId, _, _) = ResolveActiveControlTargets();
        if (_hydBundle is null || net is null || pumpId is null) return;
        if (net.Definition.TryGetLinkIndex(pumpId, out int idx))
        {
            bool next = !net.PumpPowered[idx];
            _hydBundle.Engine.EnqueueCommand(net.Definition.NetworkId, pumpId, HydraulicCommandKind.SetPumpPower, boolValue: next, reason: "UI");
            _ui.SetStatusToast($"{pumpId} Power: {(next ? "ON" : "LOST")}");
        }
    }

    private void OnPumpSpeedChanged(double speedFrac)
    {
        (HydraulicNetworkRuntime? net, string? pumpId, _, _) = ResolveActiveControlTargets();
        if (_hydBundle is null || net is null || pumpId is null) return;
        _hydBundle.Engine.EnqueueCommand(net.Definition.NetworkId, pumpId, HydraulicCommandKind.SetPumpSpeed, speedFrac, reason: "UI");
    }

    private void OnValveOpeningChanged(double openingFrac)
    {
        (HydraulicNetworkRuntime? net, _, string? valveId, _) = ResolveActiveControlTargets();
        if (_hydBundle is null || net is null || valveId is null) return;
        _hydBundle.Engine.EnqueueCommand(net.Definition.NetworkId, valveId, HydraulicCommandKind.SetValveOpening, openingFrac, reason: "UI");
    }

    private void OnDemandChanged(double demandM3h)
    {
        (HydraulicNetworkRuntime? net, _, _, string? consId) = ResolveActiveControlTargets();
        if (_hydBundle is null || net is null || consId is null) return;
        _hydBundle.Engine.EnqueueCommand(net.Definition.NetworkId, consId, HydraulicCommandKind.SetConsumerDemand, UnitConversions.FlowM3hToM3s(demandM3h), reason: "UI");
    }

    private void OnToggleFault()
    {
        (HydraulicNetworkRuntime? net, string? pumpId, string? valveId, _) = ResolveActiveControlTargets();
        if (_hydBundle is null || net is null) return;
        string? target = pumpId ?? valveId;
        if (target is null || !net.Definition.TryGetLinkIndex(target, out int idx)) return;
        bool currentlyFaulted = net.Definition.Links[idx].Kind == HydraulicLinkKind.Pump ? net.PumpFaulted[idx] : net.ValveFaultedStuck[idx];
        HydraulicCommandKind cmd = currentlyFaulted ? HydraulicCommandKind.ClearEquipmentFault : HydraulicCommandKind.InjectEquipmentFault;
        _hydBundle.Engine.EnqueueCommand(net.Definition.NetworkId, target, cmd, reason: "UI");
        _ui.SetStatusToast($"{target}: {(currentlyFaulted ? "Fault Cleared" : "FAULT INJECTED")}");
    }

    private void OnSaveHydraulicSnapshot()
    {
        if (_hydBundle is null) return;
        _hydStore.SaveHydraulic(_quickSavePath, _hydBundle.Engine.CreateSnapshot());
        _ui.SetStatusToast($"Saved tick {_hydBundle.Engine.Clock.Tick}");
    }

    private void OnLoadHydraulicSnapshot()
    {
        if (_hydBundle is null || !File.Exists(_quickSavePath))
        {
            _ui.SetStatusToast("No snapshot saved yet");
            return;
        }
        try
        {
            HydraulicEngineSnapshot snap = _hydStore.LoadHydraulic(_quickSavePath);
            if (!string.Equals(snap.ScenarioId, _hydBundle.Engine.ScenarioId, StringComparison.Ordinal))
            {
                _ui.SetStatusToast($"Snapshot is for {snap.ScenarioId}");
                return;
            }
            _hydBundle.Engine.RestoreSnapshot(snap);
            _hydHistory.Clear();
            ExecutePhysicsTickAndSync();
            SyncControlSlidersFromActiveNetwork();
            _ui.SetStatusToast($"Loaded tick {snap.Tick}");
        }
        catch (Exception ex)
        {
            _ui.SetStatusToast($"Load err: {ex.Message}");
        }
    }

    private void FocusOnScenarioDefaultCamera(ScalabilityScenarioManifest manifest, bool immediate)
    {
        float dist = manifest.ScenarioId switch
        {
            ScalabilityScenarioId.PilotM1 => 14.2f,
            ScalabilityScenarioId.S1 => 25.5f,
            ScalabilityScenarioId.S2 => 44.0f,
            ScalabilityScenarioId.S3 => 84.0f,
            ScalabilityScenarioId.S4 => 118.0f,
            ScalabilityScenarioId.S5 => 165.0f,
            _ => 24.0f
        };
        float pitch = manifest.ScenarioId >= ScalabilityScenarioId.S3 ? 38.0f : 32.0f;
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.4f, 0.0f), 34.0f, pitch, dist, immediate);
    }

    private void ConfigureBenchmarkCamera()
    {
        ScalabilityScenarioManifest? manifest = _hybridRenderer.CurrentManifest;
        if (manifest is null) return;

        float dist = manifest.ScenarioId switch
        {
            ScalabilityScenarioId.PilotM1 => 14.2f,
            ScalabilityScenarioId.S1 => 25.0f,
            ScalabilityScenarioId.S2 => 42.0f,
            ScalabilityScenarioId.S3 => 78.0f,
            ScalabilityScenarioId.S4 => 110.0f,
            ScalabilityScenarioId.S5 => 148.0f,
            _ => 25.0f
        };
        _cameraController.ConfigureSweepAnchor(new Vector3(0.0f, 1.4f, 0.0f), dist);
        _cameraController.BenchmarkStaticCamera = _benchCameraMode == "static";
        _cameraController.BenchmarkSweepEnabled = _benchCameraMode != "static";
        _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: true);
    }

    private void ConfigureEnvironment(VisualProposal palette, ScalabilityScenarioManifest manifest)
    {
        Godot.Environment env = _worldEnv.Environment;
        ProceduralSkyMaterial skyMat = new();

        if (palette == VisualProposal.TechnicalRealism)
        {
            skyMat.SkyTopColor = new Color("#5E7991");
            skyMat.SkyHorizonColor = new Color("#BAC6CF");
            skyMat.GroundBottomColor = new Color("#4E504C");
            skyMat.GroundHorizonColor = new Color("#91928B");
            _sunLight.LightColor = new Color("#FFF6EA");
            _sunLight.LightEnergy = 1.85f;
            _sunLight.RotationDegrees = new Vector3(-42.0f, -38.0f, 0.0f);
            env.AmbientLightEnergy = 0.72f;
            env.TonemapMode = Godot.Environment.ToneMapper.Aces;
            env.TonemapExposure = 1.00f;
            env.AdjustmentSaturation = 0.96f;
        }
        else if (palette == VisualProposal.StylizedDiorama)
        {
            skyMat.SkyTopColor = new Color("#6588A3");
            skyMat.SkyHorizonColor = new Color("#C8D4DC");
            skyMat.GroundBottomColor = new Color("#635E55");
            skyMat.GroundHorizonColor = new Color("#A6A093");
            _sunLight.LightColor = new Color("#FFF1DD");
            _sunLight.LightEnergy = 2.02f;
            _sunLight.RotationDegrees = new Vector3(-46.0f, -32.0f, 0.0f);
            env.AmbientLightEnergy = 0.84f;
            env.TonemapMode = Godot.Environment.ToneMapper.Filmic;
            env.TonemapExposure = 1.04f;
            env.AdjustmentSaturation = 1.02f;
        }
        else // Approved AdaptiveHybrid (AIR)
        {
            skyMat.SkyTopColor = new Color("#618099");
            skyMat.SkyHorizonColor = new Color("#C1CED7");
            skyMat.GroundBottomColor = new Color("#595851");
            skyMat.GroundHorizonColor = new Color("#9B988E");
            _sunLight.LightColor = new Color("#FFF4E4");
            _sunLight.LightEnergy = 1.94f;
            _sunLight.RotationDegrees = new Vector3(-44.0f, -35.0f, 0.0f);
            env.AmbientLightEnergy = 0.78f;
            env.TonemapMode = Godot.Environment.ToneMapper.Aces;
            env.TonemapExposure = 1.02f;
            env.AdjustmentSaturation = 0.99f;
        }

        env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
        env.AmbientLightSkyContribution = 0.82f;
        env.AdjustmentEnabled = true;
        env.AdjustmentContrast = 1.03f;
        env.BackgroundMode = Godot.Environment.BGMode.Sky;
        env.Sky = new Sky { SkyMaterial = skyMat };
        env.GlowEnabled = false;
        env.SsrEnabled = false;
        env.SsilEnabled = false;
        env.VolumetricFogEnabled = false;
        env.FogEnabled = true;
        env.FogLightColor = new Color("#BAC7D0");
        env.FogDensity = manifest.ScenarioId >= ScalabilityScenarioId.S3 ? 0.0018f : 0.0038f;
    }

    private static string GetActiveRendererName()
    {
        string runtime = RenderingServer.GetCurrentRenderingMethod();
        return string.IsNullOrWhiteSpace(runtime)
            ? ProjectSettings.GetSetting("rendering/renderer/rendering_method").AsString()
            : runtime;
    }

    private void ApplyGraphicsPreset(GraphicsQualityPreset preset)
    {
        _activeQuality = preset;
        _hybridRenderer.SetQualityLodBias(preset);

        Viewport vp = GetViewport();
        Godot.Environment env = _worldEnv.Environment;
        string activeRenderer = GetActiveRendererName();
        bool supportsSsao = string.Equals(activeRenderer, "forward_plus", StringComparison.OrdinalIgnoreCase);
        float shadowSpan = _activeScenario >= ScalabilityScenarioId.S3 ? 95.0f : 44.0f;

        switch (preset)
        {
            case GraphicsQualityPreset.Low:
                vp.Msaa3D = Viewport.Msaa.Disabled;
                vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                vp.Scaling3DScale = 0.85f;
                _sunLight.ShadowEnabled = true;
                _sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal;
                _sunLight.DirectionalShadowMaxDistance = Math.Min(shadowSpan, 48.0f);
                if (supportsSsao) env.SsaoEnabled = false;
                break;

            case GraphicsQualityPreset.Medium:
                vp.Msaa3D = Viewport.Msaa.Disabled;
                vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
                vp.Scaling3DScale = 1.0f;
                _sunLight.ShadowEnabled = true;
                _sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
                _sunLight.DirectionalShadowMaxDistance = shadowSpan;
                if (supportsSsao) env.SsaoEnabled = false;
                break;

            case GraphicsQualityPreset.High:
                vp.Msaa3D = Viewport.Msaa.Msaa2X;
                vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
                vp.Scaling3DScale = 1.0f;
                _sunLight.ShadowEnabled = true;
                _sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
                _sunLight.DirectionalShadowMaxDistance = shadowSpan * 1.25f;
                if (supportsSsao)
                {
                    env.SsaoEnabled = true;
                    env.SsaoRadius = 0.9f;
                    env.SsaoIntensity = 1.3f;
                }
                break;
        }

        _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: false);
        SyncUiHeader();
    }

    private void OnQuickView(int viewIdx)
    {
        ScalabilityScenarioManifest? manifest = _hybridRenderer.CurrentManifest;
        if (manifest is null) return;
        if (viewIdx == 0)
        {
            FocusOnScenarioDefaultCamera(manifest, immediate: false);
        }
        else if (viewIdx == 1)
        {
            EquipmentEntity? target = _hybridRenderer.SelectedEquipment
                ?? manifest.Equipments.FirstOrDefault(e => e.Catalog.AssetKey == "pump_centrifugal_skid")
                ?? manifest.Equipments[0];
            Vec3D p = target.GetWorldBoundsCenter();
            _cameraController.SetCustomPose(new Vector3((float)p.X, (float)p.Y + 0.3f, (float)p.Z), 28.0f, 22.0f, 5.2f, immediate: false);
        }
        else
        {
            float dist = Math.Clamp((float)Math.Max(manifest.WorldSpanX, manifest.WorldSpanZ) * 1.12f, 20.0f, 210.0f);
            _cameraController.SetCustomPose(new Vector3(0.0f, 1.2f, 0.0f), -32.0f, 44.0f, dist, immediate: false);
        }
    }

    private void OnSectorStep(int delta)
    {
        ScalabilityScenarioManifest? manifest = _hybridRenderer.CurrentManifest;
        if (manifest is null || manifest.Sectors.Count == 0) return;
        _activeSectorIndex = (_activeSectorIndex + delta + manifest.Sectors.Count) % manifest.Sectors.Count;
        SectorDefinition sec = manifest.Sectors[_activeSectorIndex];
        _cameraController.SetCustomPose(
            new Vector3((float)sec.Center.X, 1.4f, (float)sec.Center.Z),
            34.0f, 32.0f, (float)sec.RecommendedCameraDistance, immediate: false);
        SyncUiHeader();
    }

    private void SyncUiHeader()
    {
        ScalabilityScenarioManifest? manifest = _hybridRenderer.CurrentManifest;
        bool isEn = _ui.CurrentLanguage == UiLanguage.En;
        string scenLabel = _physicsMode && _hydBundle is not null
            ? (isEn ? $"{_hydBundle.TitleEn} — {_hydBundle.DescriptionEn}" : $"{_hydBundle.TitlePt} — {_hydBundle.DescriptionPt}")
            : (manifest?.Label ?? _activeScenario.ToString());
        string secLabel = (manifest is not null && manifest.Sectors.Count > _activeSectorIndex)
            ? (isEn ? manifest.Sectors[_activeSectorIndex].DisplayNameEn : manifest.Sectors[_activeSectorIndex].DisplayNamePt)
            : "SEC-01";
        bool paused = _hydBundle?.Engine.IsPaused ?? false;
        double speed = _hydBundle?.Engine.SpeedMultiplier ?? 1.0;

        _ui.SyncState(
            _physicsMode, _activeHydScenario, _dataOverlay, paused, speed,
            _activeScenario, _activeRenderMode, _activeQuality,
            _hybridRenderer.SelectedEquipment, scenLabel, secLabel, _lodDebugOverlay, _stateStressEnabled);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_benchMode) return;

        if (@event is InputEventKey f4 && f4.Pressed && !f4.Echo && f4.Keycode == Key.F4)
        {
            SwitchWorkspaceMode(IsM3WorkspaceActive ? WorkspaceMode.M2Scenarios : WorkspaceMode.M3Build);
            return;
        }

        if (IsM3WorkspaceActive)
        {
            HandleM3UnhandledInput(@event);
            return;
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Key1: if (!_physicsMode) LoadDemoScenario(_activeScenario, ScalabilityRenderMode.AirHybridInstanced, _lodDebugOverlay); break;
                case Key.Key2: if (!_physicsMode) LoadDemoScenario(_activeScenario, ScalabilityRenderMode.AirLodNodes, _lodDebugOverlay); break;
                case Key.Key3: if (!_physicsMode) LoadDemoScenario(_activeScenario, ScalabilityRenderMode.TechnicalIsolated, _lodDebugOverlay); break;
                case Key.Key4: if (!_physicsMode) LoadDemoScenario(_activeScenario, ScalabilityRenderMode.DioramaIsolated, _lodDebugOverlay); break;
                case Key.F1: ApplyGraphicsPreset(GraphicsQualityPreset.Low); break;
                case Key.F2: ApplyGraphicsPreset(GraphicsQualityPreset.Medium); break;
                case Key.F3: ApplyGraphicsPreset(GraphicsQualityPreset.High); break;
                case Key.H: _ui.SetUiVisible(!_ui.IsUiVisible); break;
                case Key.D: _ui.SetDiagnosticsVisible(true); break;
                case Key.R: OnQuickView(0); break;
                case Key.Space:
                    if (_physicsMode && _hydBundle is not null)
                    {
                        _hydBundle.Engine.SetPaused(!_hydBundle.Engine.IsPaused);
                        SyncUiHeader();
                    }
                    else
                    {
                        _demoAnimationEnabled = !_demoAnimationEnabled;
                    }
                    break;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
        {
            Camera3D cam = _cameraController.Camera;
            Vector3 from = cam.ProjectRayOrigin(mb.Position);
            Vector3 dir = cam.ProjectRayNormal(mb.Position);
            int picked = _hybridRenderer.PickEquipmentFromRay(from, dir);
            _hybridRenderer.SelectEquipmentByIndex(picked, cam);
            if (_physicsMode && _hydBundle is not null)
            {
                SyncControlSlidersFromActiveNetwork();
                _ui.UpdatePhysicsDisplay(_hydBundle, _latestHydResults, _hydHistory, _lastPhysicsTickMs);
            }
            SyncUiHeader();
        }
    }

    public override void _Process(double delta)
    {
        if (_worldRoot is null) return;

        _profFrameSolverMs = 0.0;
        _profFrameVisualSyncMs = 0.0;
        _profFrameBomMs = 0.0;
        _profFramePfdMs = 0.0;
        _profFrameAssistantMs = 0.0;
        _profFrameUiMs = 0.0;
        _profFrameLodMs = 0.0;
        int gc0BeforeFrame = GC.CollectionCount(0);

        _hybridRenderer.UpdateAnimations(delta, _demoAnimationEnabled);

        _lodEvalTimer += delta;
        if (_lodEvalTimer >= 0.10)
        {
            _lodEvalTimer = 0.0;
            Stopwatch swLod = Stopwatch.StartNew();
            _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: false);
            swLod.Stop();
            _profFrameLodMs = swLod.Elapsed.TotalMilliseconds;
            if (_benchMode && _benchWarmupDone) _profLodSamples.Add(_profFrameLodMs);
        }
        else
        {
            double drainMs = _hybridRenderer.DrainOnePendingDirtySector();
            if (drainMs > 0.0)
            {
                _profFrameLodMs += drainMs;
                if (_benchMode && _benchWarmupDone) _profLodSamples.Add(drainMs);
            }
        }

        if (IsM3WorkspaceActive)
        {
            ProcessM3Frame(delta);
        }
        else if (_physicsMode && _hydBundle is not null)
        {
            Stopwatch swPhys = Stopwatch.StartNew();
            IReadOnlyList<IReadOnlyDictionary<string, HydraulicStepResult>> ticksRun = _hydBundle.Engine.AdvanceFrame(delta);
            swPhys.Stop();

            if (ticksRun.Count > 0)
            {
                _latestHydResults = ticksRun[^1];
                _lastPhysicsTickMs = swPhys.Elapsed.TotalMilliseconds / ticksRun.Count;
                _lastStateDriverMs = _lastPhysicsTickMs;
                _lastVisualSyncMs = _hybridRenderer.SyncHydraulicsToVisuals(_hydBundle, _latestHydResults);
                RecordHistorySample();
                _ui.UpdatePhysicsDisplay(_hydBundle, _latestHydResults, _hydHistory, _lastPhysicsTickMs);

                if (_benchMode && _benchWarmupDone)
                {
                    _benchStateDriverSamplesMs.Add(_lastPhysicsTickMs);
                    _benchVisualSyncSamplesMs.Add(_lastVisualSyncMs);
                }
            }
        }
        else if (_stateStressEnabled && _stateDriver is not null)
        {
            _stateUpdateTimer += delta;
            if (_stateUpdateTimer >= _stateUpdateIntervalSec)
            {
                _stateUpdateTimer = 0.0;
                Stopwatch swState = Stopwatch.StartNew();
                _stateDriver.StepBatch(_stateUpdateRateFraction, _changedStateIndices);
                swState.Stop();
                _lastStateDriverMs = swState.Elapsed.TotalMilliseconds;
                _lastVisualSyncMs = _hybridRenderer.SyncOperationalStatesToVisuals(_changedStateIndices);
                if (_benchMode && _benchWarmupDone)
                {
                    _benchStateDriverSamplesMs.Add(_lastStateDriverMs);
                    _benchVisualSyncSamplesMs.Add(_lastVisualSyncMs);
                }
            }
        }

        if (_benchMode)
        {
            UpdateBenchmarkStep(delta, GC.CollectionCount(0) - gc0BeforeFrame);
        }

        _telemetryTimer += delta;
        if (_telemetryTimer >= 0.25)
        {
            _telemetryTimer = 0.0;
            UpdateTelemetryDisplay();
        }
    }

    private void UpdateTelemetryDisplay()
    {
        double fps = Engine.GetFramesPerSecond();
        double ftMs = fps > 0.01 ? 1000.0 / fps : 0.0;
        Rid vpRid = GetViewport().GetViewportRid();
        int drawCalls = (int)RenderingServer.ViewportGetRenderInfo(vpRid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
        int primitives = (int)RenderingServer.ViewportGetRenderInfo(vpRid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame);
        double ramMb = Performance.GetMonitor(Performance.Monitor.MemoryStatic) / (1024.0 * 1024.0);
        double vramMb = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / (1024.0 * 1024.0);
        Vector2I vpSize = (Vector2I)GetViewport().GetVisibleRect().Size;
        HybridRenderStats stats = _hybridRenderer.GetStats(_lastStateDriverMs, _lastVisualSyncMs);

        _ui.UpdateTelemetry(fps, ftMs, drawCalls, primitives, ramMb, vramMb, GetActiveRendererName(), vpSize, stats);
    }

    private void UpdateBenchmarkStep(double delta, int frameGc0Delta = 0)
    {
        _benchElapsed += delta;
        if (!_benchWarmupDone)
        {
            if (_benchElapsed >= _benchWarmupSec)
            {
                _benchWarmupDone = true;
                _benchElapsed = 0.0;
                _benchFrameTimesMs.Clear();
                _benchStateDriverSamplesMs.Clear();
                _benchVisualSyncSamplesMs.Clear();
                _profSolverSamples.Clear();
                _profVisualSyncSamples.Clear();
                _profBomSamples.Clear();
                _profPfdSamples.Clear();
                _profAssistantSamples.Clear();
                _profUiSamples.Clear();
                _profLodSamples.Clear();
                _profWorstFrames.Clear();
                _profGc0Start = GC.CollectionCount(0);
                _profGc1Start = GC.CollectionCount(1);
                _profGc2Start = GC.CollectionCount(2);
                _profAllocStartBytes = GC.GetTotalAllocatedBytes(precise: false);
            }
            return;
        }

        double ftMs = delta * 1000.0;
        if (ftMs > 0.01 && ftMs < 10000.0)
        {
            _benchFrameTimesMs.Add(ftMs);
            if (_benchM3Mode && ftMs > 30.0)
            {
                _profWorstFrames.Add((
                    Math.Round(ftMs, 2),
                    Math.Round(_profFrameSolverMs, 2),
                    Math.Round(_profFrameVisualSyncMs, 2),
                    Math.Round(_profFrameBomMs, 2),
                    Math.Round(_profFramePfdMs, 2),
                    Math.Round(_profFrameAssistantMs, 2),
                    Math.Round(_profFrameUiMs, 2),
                    Math.Round(_profFrameLodMs, 2),
                    frameGc0Delta));
            }
        }

        if (_benchFrameTimesMs.Count % 20 == 1)
        {
            Rid vpRid = GetViewport().GetViewportRid();
            _benchDrawCallsSample = (int)RenderingServer.ViewportGetRenderInfo(vpRid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
            _benchPrimitivesSample = (int)RenderingServer.ViewportGetRenderInfo(vpRid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame);
            _benchObjectsVisibleSample = (int)RenderingServer.ViewportGetRenderInfo(vpRid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.ObjectsInFrame);
            double ramMb = Performance.GetMonitor(Performance.Monitor.MemoryStatic) / (1024.0 * 1024.0);
            double vramMb = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.VideoMemUsed) / (1024.0 * 1024.0);
            if (ramMb > _benchPeakStaticRamMb) _benchPeakStaticRamMb = ramMb;
            if (vramMb > _benchPeakVideoMemMb) _benchPeakVideoMemMb = vramMb;
        }

        if (_benchElapsed >= _benchDurationSec)
        {
            FinalizeBenchmarkAndQuit();
        }
    }

    private void FinalizeBenchmarkAndQuit()
    {
        _benchMode = false;
        List<double> sorted = _benchFrameTimesMs.OrderBy(x => x).ToList();
        int n = sorted.Count;
        double avgFt = n > 0 ? sorted.Average() : 0.0;
        double medFt = n > 0 ? sorted[n / 2] : 0.0;
        double p95Ft = n > 0 ? sorted[(int)Math.Min(n - 1, Math.Floor(n * 0.95))] : 0.0;
        double p99Ft = n > 0 ? sorted[(int)Math.Min(n - 1, Math.Floor(n * 0.99))] : 0.0;
        int worst1Count = Math.Max(1, (int)Math.Ceiling(n * 0.01));
        double worst1AvgFt = n > 0 ? sorted.Skip(n - worst1Count).Average() : 0.0;

        HybridRenderStats stats = _hybridRenderer.GetStats(_lastStateDriverMs, _lastVisualSyncMs);
        Vector2I vpSize = (Vector2I)GetViewport().GetVisibleRect().Size;

        bool m3MassOk = !_benchM3Mode || (_m3LatestHydResults.Count > 0 && _m3LatestHydResults.Values.All(r => r.Converged && r.Audit.MassConservedWithinTolerance));
        bool massConserved = _benchM3Mode
            ? m3MassOk
            : (!_benchM2PhysicsMode || (_latestHydResults.Count > 0 && _latestHydResults.Values.All(r => r.Converged && r.Audit.MassConservedWithinTolerance)));
        double maxMassErr = _benchM3Mode && _m3LatestHydResults.Count > 0
            ? _m3LatestHydResults.Values.Max(r => Math.Abs(r.Audit.CumulativeMassBalanceErrorM3))
            : (_benchM2PhysicsMode && _latestHydResults.Count > 0
                ? _latestHydResults.Values.Max(r => Math.Abs(r.Audit.CumulativeMassBalanceErrorM3))
                : 0.0);

        var report = new
        {
            timestampUtc = DateTime.UtcNow.ToString("O"),
            engineVersion = Engine.GetVersionInfo()["string"].AsString(),
            gpuAdapter = RenderingServer.GetVideoAdapterName(),
            rendererMethod = GetActiveRendererName(),
            physicsActive = _benchM2PhysicsMode || _benchM3Mode,
            automationActive = _benchM4Mode,
            scenario = _benchM4Mode ? $"M4_Automated_{_benchM4Equipments}eq" : (_benchM3Mode ? $"M3_Project_{_benchM3Equipments}eq" : (_benchM2PhysicsMode ? _activeHydScenario.ToString() : _activeScenario.ToString())),
            controllersCount = _m4Engine?.Controllers.Count ?? 0,
            registeredSignals = _m4Engine?.Registry.Count ?? 0,
            logicalScansExecuted = _m4Engine?.TotalLogicalScansExecuted ?? 0,
            renderMode = _activeRenderMode.ToString(),
            qualityPreset = _activeQuality.ToString(),
            cameraMode = _benchCameraMode,
            selectionActive = _benchSelectEquip,
            stateUpdateFraction = _stateStressEnabled ? _stateUpdateRateFraction : 0.0,
            resolution = $"{vpSize.X}x{vpSize.Y}",
            warmupSeconds = _benchWarmupSec,
            measuredSeconds = Math.Round(_benchElapsed, 2),
            framesMeasured = n,
            loadTimeMs = Math.Round(_loadTimeMs, 2),
            m3CompileMs = Math.Round(_m3CompileMs, 2),
            avgFps = Math.Round(avgFt > 0.001 ? 1000.0 / avgFt : 0.0, 2),
            medianFps = Math.Round(medFt > 0.001 ? 1000.0 / medFt : 0.0, 2),
            low1PercentFps = Math.Round(worst1AvgFt > 0.001 ? 1000.0 / worst1AvgFt : 0.0, 2),
            avgFrameTimeMs = Math.Round(avgFt, 3),
            medianFrameTimeMs = Math.Round(medFt, 3),
            p95FrameTimeMs = Math.Round(p95Ft, 3),
            p99FrameTimeMs = Math.Round(p99Ft, 3),
            drawCalls = _benchDrawCallsSample,
            primitivesTriangles = _benchPrimitivesSample,
            visibleObjectsInFrame = _benchObjectsVisibleSample,
            equipmentCount = stats.EquipmentCount,
            connectionCount = _benchM3Mode ? _m3Project.Connections.Count : 0,
            infrastructurePropCount = stats.InfrastructurePropCount,
            hydraulicNetworks = _benchM3Mode ? (_m3Compiled?.Engine?.Networks.Count ?? 0) : (_hydBundle?.Engine.Networks.Count ?? 0),
            hydraulicNodes = _benchM3Mode ? (_m3Compiled?.TotalHydraulicNodes ?? 0) : (_hydBundle?.TotalHydraulicNodes ?? 0),
            hydraulicLinks = _benchM3Mode ? (_m3Compiled?.TotalHydraulicLinks ?? 0) : (_hydBundle?.TotalHydraulicLinks ?? 0),
            physicsTicksExecuted = _benchM3Mode ? (_m3Compiled?.Engine?.Clock.Tick ?? 0) : (_hydBundle?.Engine.Clock.Tick ?? 0),
            massConserved,
            maxMassBalanceErrorM3 = maxMassErr,
            lod0Count = stats.Lod0Count,
            lod1Count = stats.Lod1Count,
            lod2Count = stats.Lod2Count,
            lod3Count = stats.Lod3Count,
            activeLod0Nodes = stats.ActiveLod0Nodes,
            activeMultiMeshBatches = stats.ActiveMultiMeshBatches,
            avgStateDriverMs = Math.Round(_benchStateDriverSamplesMs.Count > 0 ? _benchStateDriverSamplesMs.Average() : 0.0, 3),
            avgVisualSyncMs = Math.Round(_benchVisualSyncSamplesMs.Count > 0 ? _benchVisualSyncSamplesMs.Average() : 0.0, 3),
            profileBreakdown = new
            {
                solverAvgMs = Math.Round(_profSolverSamples.Count > 0 ? _profSolverSamples.Average() : 0.0, 3),
                solverMaxMs = Math.Round(_profSolverSamples.Count > 0 ? _profSolverSamples.Max() : 0.0, 3),
                visualSyncAvgMs = Math.Round(_profVisualSyncSamples.Count > 0 ? _profVisualSyncSamples.Average() : 0.0, 3),
                visualSyncMaxMs = Math.Round(_profVisualSyncSamples.Count > 0 ? _profVisualSyncSamples.Max() : 0.0, 3),
                bomAvgMs = Math.Round(_profBomSamples.Count > 0 ? _profBomSamples.Average() : 0.0, 3),
                bomMaxMs = Math.Round(_profBomSamples.Count > 0 ? _profBomSamples.Max() : 0.0, 3),
                pfdAvgMs = Math.Round(_profPfdSamples.Count > 0 ? _profPfdSamples.Average() : 0.0, 3),
                pfdMaxMs = Math.Round(_profPfdSamples.Count > 0 ? _profPfdSamples.Max() : 0.0, 3),
                assistantAvgMs = Math.Round(_profAssistantSamples.Count > 0 ? _profAssistantSamples.Average() : 0.0, 3),
                assistantMaxMs = Math.Round(_profAssistantSamples.Count > 0 ? _profAssistantSamples.Max() : 0.0, 3),
                uiUpdateAvgMs = Math.Round(_profUiSamples.Count > 0 ? _profUiSamples.Average() : 0.0, 3),
                uiUpdateMaxMs = Math.Round(_profUiSamples.Count > 0 ? _profUiSamples.Max() : 0.0, 3),
                lodEvalAvgMs = Math.Round(_profLodSamples.Count > 0 ? _profLodSamples.Average() : 0.0, 3),
                lodEvalMaxMs = Math.Round(_profLodSamples.Count > 0 ? _profLodSamples.Max() : 0.0, 3),
                gcGen0 = GC.CollectionCount(0) - _profGc0Start,
                gcGen1 = GC.CollectionCount(1) - _profGc1Start,
                gcGen2 = GC.CollectionCount(2) - _profGc2Start,
                allocatedMbTotal = Math.Round((GC.GetTotalAllocatedBytes(precise: false) - _profAllocStartBytes) / (1024.0 * 1024.0), 2),
                topSpikeFrames = _profWorstFrames.OrderByDescending(x => x.FrameMs).Take(8).Select(x => new
                {
                    frameMs = x.FrameMs, solverMs = x.SolverMs, syncMs = x.SyncMs,
                    bomMs = x.BomMs, pfdMs = x.PfdMs, assistMs = x.AssistMs,
                    uiMs = x.UiMs, lodMs = x.LodMs, gc0 = x.Gc0
                }).ToList()
            },
            staticRamMb = Math.Round(_benchPeakStaticRamMb, 2),
            videoMemMb = Math.Round(_benchPeakVideoMemMb, 2),
            processWorkingSetMb = Math.Round(System.Environment.WorkingSet / (1024.0 * 1024.0), 2)
        };

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (!string.IsNullOrWhiteSpace(_benchOutPath))
        {
            string full = Path.GetFullPath(_benchOutPath);
            string? dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, json);
        }

        string statusTag = _benchM3Mode ? "M3_BENCH" : (_benchM2PhysicsMode ? "M2_BENCH" : "M11_BENCH");
        GD.Print($"{statusTag}_RESULT scen={report.scenario} phys={report.physicsActive} avgFPS={report.avgFps} 1%low={report.low1PercentFps} P95={report.p95FrameTimeMs}ms draws={report.drawCalls} physTick={report.avgStateDriverMs}ms sync={report.avgVisualSyncMs}ms massOk={report.massConserved}");
        GD.Print($"{statusTag}_STATUS={(massConserved ? "PASS" : "FAIL")}");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, massConserved ? 0 : 1);
    }

    private async Task WaitFrames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task SavePngAsync(string dir, string file)
    {
        _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: false);
        await WaitFrames(5);
        Image img = GetViewport().GetTexture().GetImage();
        string full = Path.Combine(dir, file);
        img.SavePng(full);
        GD.Print($"CAPTURED: {full} ({img.GetWidth()}x{img.GetHeight()})");
    }

    private async Task RunM2VisualQaCapturesAsync(string outDir)
    {
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "reports", "visual_qa_m2"))
            : Path.GetFullPath(outDir);
        Directory.CreateDirectory(targetDir);

        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        _ui.SetUiVisible(true);
        _ui.SetDiagnosticsVisible(false);

        // 1. H04 Pump & System Curve in PT-BR and EN (Natural AIR + live tank levels + flow chevrons + operational HUD!)
        _dataOverlay = HydraulicVisualOverlayMode.None;
        LoadHydraulicScenario(HydraulicScenarioId.H04_PumpSystemCurve);
        _hydBundle!.Engine.SetPaused(true);
        for (int i = 0; i < 20; i++) ExecutePhysicsTickAndSync();
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.4f, 0.0f), 34.0f, 30.0f, 14.5f, true);
        _ui.SetLanguage(UiLanguage.PtBr);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_h04_pump_station_ptbr.png");

        _ui.SetLanguage(UiLanguage.En);
        SyncUiHeader();
        _ui.UpdatePhysicsDisplay(_hydBundle, _latestHydResults, _hydHistory, _lastPhysicsTickMs);
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_h04_pump_station_en.png");

        // 2. H06 Valve Shutoff (0%) -> Dead-head alarm + zero flow + non-zero shutoff electrical power
        _ui.SetLanguage(UiLanguage.PtBr);
        LoadHydraulicScenario(HydraulicScenarioId.H06_ValveThrottleShutoff);
        _hydBundle!.Engine.SetPaused(true);
        _hydBundle.Engine.EnqueueCommand("NET-H06", "FCV-01", HydraulicCommandKind.SetValveOpening, 0.0);
        for (int i = 0; i < 4; i++) ExecutePhysicsTickAndSync();
        SyncControlSlidersFromActiveNetwork();
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.3f, 0.0f), 30.0f, 26.0f, 13.0f, true);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_h06_shutoff_deadhead.png");

        // 3. H08 Recirculation Loop with Flow Overlay active
        _dataOverlay = HydraulicVisualOverlayMode.Flow;
        LoadHydraulicScenario(HydraulicScenarioId.H08_RecirculationLoop);
        _hydBundle!.Engine.SetPaused(true);
        for (int i = 0; i < 15; i++) ExecutePhysicsTickAndSync();
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.4f, 0.0f), 36.0f, 31.0f, 14.2f, true);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_h08_recirculation_flow_overlay.png");

        // 4. H09 Empty source + full destination overflow boundary with Level Overlay
        _dataOverlay = HydraulicVisualOverlayMode.Level;
        LoadHydraulicScenario(HydraulicScenarioId.H09_EmptyFullOverflow);
        _hydBundle!.Engine.SetPaused(true);
        for (int i = 0; i < 36; i++) ExecutePhysicsTickAndSync();
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.4f, 0.0f), 34.0f, 30.0f, 14.2f, true);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_h09_overflow_boundary.png");

        // 5. H12 Multi-Facility Simultaneous Operation (Shared Header + Independent)
        _dataOverlay = HydraulicVisualOverlayMode.None;
        LoadHydraulicScenario(HydraulicScenarioId.H12_MultiFacilitySharedHeader);
        _hydBundle!.Engine.SetPaused(true);
        for (int i = 0; i < 20; i++) ExecutePhysicsTickAndSync();
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.5f, 0.0f), 34.0f, 32.0f, 26.0f, true);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_h12_multifacility.png");

        // 6. Live Physics S3 (500 equipments, 50 live hydraulic networks!) with Pressure & Energy Overlays + Diagnostics
        _ui.SetDiagnosticsVisible(true);
        _dataOverlay = HydraulicVisualOverlayMode.Pressure;
        LoadHydraulicScenario(HydraulicScenarioId.LiveComplex_S3_500Eq);
        _hydBundle!.Engine.SetPaused(true);
        for (int i = 0; i < 10; i++) ExecutePhysicsTickAndSync();
        _cameraController.SetCustomPose(new Vector3(-18.0f, 1.8f, 14.0f), 36.0f, 34.0f, 58.0f, true);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_live_s3_500eq_pressure_overlay.png");

        _dataOverlay = HydraulicVisualOverlayMode.Energy;
        _hybridRenderer.SetDataOverlayMode(_dataOverlay);
        _hybridRenderer.SyncHydraulicsToVisuals(_hydBundle, _latestHydResults);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "m2_live_s3_500eq_energy_overlay.png");

        GD.Print("M2_VISUAL_QA_CAPTURE=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    private async Task RunM11VisualQaCapturesAsync(string outDir)
    {
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "reports", "visual_qa_m1_1"))
            : Path.GetFullPath(outDir);
        Directory.CreateDirectory(targetDir);

        _demoAnimationEnabled = false;
        _ui.SetUiVisible(false);
        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);

        LoadDemoScenario(ScalabilityScenarioId.S1, ScalabilityRenderMode.AirHybridInstanced, false);
        EquipmentEntity pump = _hybridRenderer.CurrentManifest!.Equipments.First(e => e.Catalog.AssetKey == "pump_centrifugal_skid");
        Vec3D pp = pump.GetWorldBoundsCenter();
        _cameraController.SetCustomPose(new Vector3((float)pp.X, (float)pp.Y + 0.25f, (float)pp.Z), 28.0f, 20.0f, 4.8f, true);
        await SavePngAsync(targetDir, "air_closeup_lod0.png");

        _cameraController.SetCustomPose(new Vector3(0f, 1.4f, 0f), 34.0f, 32.0f, 26.0f, true);
        await SavePngAsync(targetDir, "air_s1_25eq_unit.png");

        GD.Print("M11_VISUAL_QA_CAPTURE=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    private async Task RunFlyoverCaptureAsync(string outDir)
    {
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "reports", "visual_qa_m1_1", "flyover_frames"))
            : Path.GetFullPath(outDir);
        Directory.CreateDirectory(targetDir);

        _demoAnimationEnabled = true;
        _ui.SetUiVisible(false);
        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        LoadDemoScenario(ScalabilityScenarioId.S3, ScalabilityRenderMode.AirHybridInstanced, false);

        EquipmentEntity focusPump = _hybridRenderer.CurrentManifest!.Equipments.First(e => e.Catalog.AssetKey == "pump_centrifugal_skid");
        Vec3D p = focusPump.GetWorldBoundsCenter();
        Vector3 startTarget = new((float)p.X, (float)p.Y + 0.3f, (float)p.Z);
        Vector3 endTarget = new(0.0f, 1.6f, 0.0f);

        const int totalFrames = 120;
        for (int f = 0; f < totalFrames; f++)
        {
            float t = f / (float)(totalFrames - 1);
            float ease = t * t * (3.0f - 2.0f * t);
            Vector3 tgt = startTarget.Lerp(endTarget, ease);
            float dist = Mathf.Lerp(4.8f, 88.0f, MathF.Pow(ease, 1.35f));
            float pitch = Mathf.Lerp(19.0f, 38.0f, ease);
            float yaw = Mathf.Lerp(26.0f, 44.0f, ease);

            _cameraController.SetCustomPose(tgt, yaw, pitch, dist, immediate: true);
            _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: false);
            _hybridRenderer.UpdateAnimations(1.0 / 30.0, true);
            await WaitFrames(2);

            Image img = GetViewport().GetTexture().GetImage();
            img.SavePng(Path.Combine(targetDir, $"frame_{f:0000}.png"));
        }

        GD.Print($"M11_FLYOVER_CAPTURE=PASS ({totalFrames} frames -> {targetDir})");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    private void RunHeadlessSmoke(int ticks, string? expectedDigest)
    {
        CommandResult step = _workspace.Execute(new StepSimulationCommand(ticks));
        SimulationSummaryDto summary = _workspace.GetSummary();

        bool digestOk = string.IsNullOrEmpty(expectedDigest)
                        || string.Equals(summary.CanonicalDigest, expectedDigest, StringComparison.Ordinal);

        // Also run an M2 Hydraulic Engine + M3 Workspace quick smoke inside headless Godot to verify Core/Godot runtime binding!
        HydraulicScenarioBundle h04 = HydraulicScenarioLibrary.CreateScenario(HydraulicScenarioId.H04_PumpSystemCurve);
        HydraulicStepResult r04 = h04.Engine.StepTicks(10)["NET-H04"];
        bool m2Ok = r04.Converged && r04.Audit.MassConservedWithinTolerance;

        string wsRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        IndustrialCatalog m3Cat = IndustrialCatalog.LoadDefault(wsRoot);
        IndustrialProject m3Proj = ProjectBenchmarkFactory.CreateShowcaseTransferProject(m3Cat);
        ProjectCompilationResult m3Comp = ProjectToHydraulicCompiler.Compile(m3Proj, m3Cat);
        bool m3Ok = m3Comp.Succeeded && m3Comp.Engine is not null && m3Comp.Engine.StepTicks(5).Values.All(x => x.Converged && x.Audit.MassConservedWithinTolerance);

        IndustrialProject m4Proj = AutomationBenchmarkFactory.CreateAutomatedShowcaseProject(m3Cat);
        ProjectAutomationCompilationResult m4Comp = ProjectToAutomationCompiler.CompileAll(m4Proj, m3Cat);
        bool m4Ok = m4Comp.HydraulicSucceeded && m4Comp.AllControllersCompiled && m4Comp.AutomationEngine is not null;
        if (m4Ok)
        {
            for (int t = 0; t < 10; t++) m4Comp.AutomationEngine!.StepCoSimulationTick();
            m4Ok = m4Comp.AutomationEngine!.Controllers[0].ExecutedScans >= 25
                   && m4Comp.AutomationEngine.LatestHydraulicResults.Values.All(x => x.Converged && x.Audit.MassConservedWithinTolerance);
        }

        bool passed = step.Succeeded && summary.InvariantsValid && digestOk && m2Ok && m3Ok && m4Ok;

        GD.Print($"GODOT_SMOKE_ENGINE={Engine.GetVersionInfo()["string"]}");
        GD.Print($"GODOT_SMOKE_TICK={summary.Tick}");
        GD.Print($"GODOT_SMOKE_INVARIANTS={summary.InvariantsValid}");
        GD.Print($"GODOT_SMOKE_DIGEST={summary.CanonicalDigest}");
        GD.Print($"GODOT_SMOKE_M2_HYDRAULICS={m2Ok} (Q={r04.Links[1].FlowRateM3s:F4}m3s err={r04.Audit.CumulativeMassBalanceErrorM3:E2})");
        GD.Print($"GODOT_SMOKE_M3_WORKSPACE={m3Ok} (items={m3Cat.Items.Count} eq={m3Proj.Equipments.Count} conn={m3Proj.Connections.Count})");
        GD.Print($"GODOT_SMOKE_M4_AUTOMATION={m4Ok} (plcs={m4Comp.AutomationEngine?.Controllers.Count ?? 0} scans={m4Comp.AutomationEngine?.TotalLogicalScansExecuted ?? 0} sigs={m4Comp.AutomationEngine?.Registry.Count ?? 0})");
        GD.Print($"GODOT_SMOKE_STATUS={(passed ? "PASS" : "FAIL")}");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, passed ? 0 : 1);
    }

    private static ScalabilityScenarioId ParseScenario(string s) => s.Trim().ToLowerInvariant() switch
    {
        "pilot" or "m1" => ScalabilityScenarioId.PilotM1,
        "s1" => ScalabilityScenarioId.S1,
        "s2" => ScalabilityScenarioId.S2,
        "s3" => ScalabilityScenarioId.S3,
        "s4" => ScalabilityScenarioId.S4,
        "s5" => ScalabilityScenarioId.S5,
        _ => ScalabilityScenarioId.S1
    };

    private static HydraulicScenarioId ParseHydraulicScenario(string s) => s.Trim().ToLowerInvariant() switch
    {
        "h01" => HydraulicScenarioId.H01_TankMassBalance,
        "h02" => HydraulicScenarioId.H02_TankToTankGravity,
        "h03" => HydraulicScenarioId.H03_TwoReservoirsPipe,
        "h04" => HydraulicScenarioId.H04_PumpSystemCurve,
        "h05" => HydraulicScenarioId.H05_ParallelPumps,
        "h06" => HydraulicScenarioId.H06_ValveThrottleShutoff,
        "h07" => HydraulicScenarioId.H07_BranchedNetwork,
        "h08" => HydraulicScenarioId.H08_RecirculationLoop,
        "h09" => HydraulicScenarioId.H09_EmptyFullOverflow,
        "h10" => HydraulicScenarioId.H10_DisconnectedDiagnostics,
        "h11" => HydraulicScenarioId.H11_MultipleIndependentNetworks,
        "h12" => HydraulicScenarioId.H12_MultiFacilitySharedHeader,
        "s1" or "live_s1" => HydraulicScenarioId.LiveComplex_S1_25Eq,
        "s2" or "live_s2" => HydraulicScenarioId.LiveComplex_S2_100Eq,
        "s3" or "live_s3" => HydraulicScenarioId.LiveComplex_S3_500Eq,
        _ => HydraulicScenarioId.H04_PumpSystemCurve
    };

    private static ScalabilityRenderMode ParseRenderMode(string s) => s.Trim().ToLowerInvariant() switch
    {
        "air" or "air_instanced" or "hybrid" => ScalabilityRenderMode.AirHybridInstanced,
        "air_lod" or "air_nodes" => ScalabilityRenderMode.AirLodNodes,
        "tech" or "technical" or "a" => ScalabilityRenderMode.TechnicalIsolated,
        "diorama" or "b" => ScalabilityRenderMode.DioramaIsolated,
        _ => ScalabilityRenderMode.AirHybridInstanced
    };

    private static GraphicsQualityPreset ParseQuality(string s) => s.Trim().ToLowerInvariant() switch
    {
        "low" => GraphicsQualityPreset.Low,
        "high" => GraphicsQualityPreset.High,
        _ => GraphicsQualityPreset.Medium
    };
}
