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
using IndustrialEmpire.Core;

namespace IndustrialEmpire.Game;

/// <summary>
/// Main entry controller for Industrial Empire:
/// - M0: Preserves deterministic headless smoke mode (-- --smoke) identically.
/// - M1.1 (0.2.1): Runs Adaptive Industrial Realism (AIR) Hybrid LOD + MultiMesh Scalability Lab
///   interactively, with automated Visual QA captures (-- --m11-capture), flyover frame capture
///   (-- --m11-flyover-frames), and reproducible scalability benchmarks (-- --m11-bench).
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

    // Benchmark state
    private bool _benchMode;
    private bool _benchWarmupDone;
    private double _benchWarmupSec = 5.0;
    private double _benchDurationSec = 60.0;
    private double _benchElapsed;
    private string _benchOutPath = "";
    private string _benchCameraMode = "sweep"; // "static" or "sweep"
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
                    break;
                case "--m11-flyover-frames":
                    flyoverMode = true;
                    break;
                case "--out-dir" when i + 1 < userArgs.Length:
                    outDir = userArgs[++i];
                    break;
                case "--m11-bench":
                    _benchMode = true;
                    break;
                case "--scenario" when i + 1 < userArgs.Length:
                    _activeScenario = ParseScenario(userArgs[++i]);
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

        InitializeWorld();
        LoadScenario(_activeScenario, _activeRenderMode, _lodDebugOverlay);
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
            GD.Print($"M11_BENCH_START scen={_activeScenario} mode={_activeRenderMode} qual={_activeQuality} cam={_benchCameraMode} stateRate={_stateUpdateRateFraction} loadMs={_loadTimeMs:F1}");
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
        _ui.ScenarioSelected += scen => LoadScenario(scen, _activeRenderMode, _lodDebugOverlay);
        _ui.RenderModeSelected += mode => LoadScenario(_activeScenario, mode, _lodDebugOverlay);
        _ui.QualitySelected += ApplyGraphicsPreset;
        _ui.CameraQuickViewRequested += OnQuickView;
        _ui.SectorStepRequested += OnSectorStep;
        _ui.ScaleFigureToggled += v => { _scaleFigureVisible = v; _hybridRenderer.SetScaleFigureVisible(v); };
        _ui.DemoAnimToggled += v => _demoAnimationEnabled = v;
        _ui.LodOverlayToggled += v => { _lodDebugOverlay = v; LoadScenario(_activeScenario, _activeRenderMode, _lodDebugOverlay); };
        _ui.StateStressToggled += v => { _stateStressEnabled = v; if (v && _stateUpdateRateFraction <= 0.0) _stateUpdateRateFraction = 0.25; };
        _ui.StepCoreRequested += () =>
        {
            _workspace.Execute(new StepSimulationCommand(10));
            _ui.UpdateCoreSummary(_workspace.GetSummary());
        };
        _ui.UpdateCoreSummary(_workspace.GetSummary());
    }

    private void LoadScenario(ScalabilityScenarioId scenario, ScalabilityRenderMode mode, bool lodOverlay)
    {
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
        _activeWorldNode = _hybridRenderer.BuildWorld(manifest, mode, lodOverlay, _cameraController.Camera);
        _worldRoot.AddChild(_activeWorldNode);
        _hybridRenderer.SetScaleFigureVisible(_scaleFigureVisible);

        ConfigureEnvironment(_hybridRenderer.ActivePalette, manifest);
        ApplyGraphicsPreset(_activeQuality);
        SyncUiHeader();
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
        else // AdaptiveHybrid (AIR): balanced commercial realism + isometric clarity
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

        // Distance-adapted light atmospheric depth so large S3-S5 complexes remain legible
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
            // Inspect first pump skid close-up (triggers LOD 0 technical detail!)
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
        string scenLabel = manifest?.Label ?? _activeScenario.ToString();
        string secLabel = (manifest is not null && manifest.Sectors.Count > _activeSectorIndex)
            ? manifest.Sectors[_activeSectorIndex].DisplayNamePt
            : "SEC-01";
        _ui.SyncState(_activeScenario, _activeRenderMode, _activeQuality, _hybridRenderer.SelectedEquipment, scenLabel, secLabel, _lodDebugOverlay, _stateStressEnabled);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_benchMode) return;

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Key1: LoadScenario(_activeScenario, ScalabilityRenderMode.AirHybridInstanced, _lodDebugOverlay); break;
                case Key.Key2: LoadScenario(_activeScenario, ScalabilityRenderMode.AirLodNodes, _lodDebugOverlay); break;
                case Key.Key3: LoadScenario(_activeScenario, ScalabilityRenderMode.TechnicalIsolated, _lodDebugOverlay); break;
                case Key.Key4: LoadScenario(_activeScenario, ScalabilityRenderMode.DioramaIsolated, _lodDebugOverlay); break;
                case Key.F1: ApplyGraphicsPreset(GraphicsQualityPreset.Low); break;
                case Key.F2: ApplyGraphicsPreset(GraphicsQualityPreset.Medium); break;
                case Key.F3: ApplyGraphicsPreset(GraphicsQualityPreset.High); break;
                case Key.H: _ui.SetUiVisible(!_ui.IsUiVisible); break;
                case Key.D: _ui.SetDiagnosticsVisible(!_ui.IsUiVisible || true); break;
                case Key.R: OnQuickView(0); break;
                case Key.Space: _demoAnimationEnabled = !_demoAnimationEnabled; break;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
        {
            Camera3D cam = _cameraController.Camera;
            Vector3 from = cam.ProjectRayOrigin(mb.Position);
            Vector3 dir = cam.ProjectRayNormal(mb.Position);
            int picked = _hybridRenderer.PickEquipmentFromRay(from, dir);
            _hybridRenderer.SelectEquipmentByIndex(picked, cam);
            SyncUiHeader();
        }
    }

    public override void _Process(double delta)
    {
        if (_worldRoot is null) return;

        _hybridRenderer.UpdateAnimations(delta, _demoAnimationEnabled);

        // Periodic LOD evaluation (10 Hz keeps LOD responsive with negligible CPU cost!)
        _lodEvalTimer += delta;
        if (_lodEvalTimer >= 0.10)
        {
            _lodEvalTimer = 0.0;
            _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: false);
        }

        // Demonstrative simultaneous state updates when enabled
        if (_stateStressEnabled && _stateDriver is not null)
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
            UpdateBenchmarkStep(delta);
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

    private void UpdateBenchmarkStep(double delta)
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
            }
            return;
        }

        double ftMs = delta * 1000.0;
        if (ftMs > 0.01 && ftMs < 10000.0) _benchFrameTimesMs.Add(ftMs);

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

        var report = new
        {
            timestampUtc = DateTime.UtcNow.ToString("O"),
            engineVersion = Engine.GetVersionInfo()["string"].AsString(),
            gpuAdapter = RenderingServer.GetVideoAdapterName(),
            rendererMethod = GetActiveRendererName(),
            scenario = _activeScenario.ToString(),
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
            infrastructurePropCount = stats.InfrastructurePropCount,
            lod0Count = stats.Lod0Count,
            lod1Count = stats.Lod1Count,
            lod2Count = stats.Lod2Count,
            lod3Count = stats.Lod3Count,
            activeLod0Nodes = stats.ActiveLod0Nodes,
            activeMultiMeshBatches = stats.ActiveMultiMeshBatches,
            avgStateDriverMs = Math.Round(_benchStateDriverSamplesMs.Count > 0 ? _benchStateDriverSamplesMs.Average() : 0.0, 3),
            avgVisualSyncMs = Math.Round(_benchVisualSyncSamplesMs.Count > 0 ? _benchVisualSyncSamplesMs.Average() : 0.0, 3),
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

        GD.Print($"M11_BENCH_RESULT scen={report.scenario} mode={report.renderMode} avgFPS={report.avgFps} 1%low={report.low1PercentFps} draws={report.drawCalls} tris={report.primitivesTriangles} lod={report.lod0Count}/{report.lod1Count}/{report.lod2Count}/{report.lod3Count}");
        GD.Print("M11_BENCH_STATUS=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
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

    private async Task RunM11VisualQaCapturesAsync(string outDir)
    {
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "reports", "visual_qa_m1_1"))
            : Path.GetFullPath(outDir);
        Directory.CreateDirectory(targetDir);

        _demoAnimationEnabled = false;
        _ui.SetUiVisible(false);
        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);

        // 1. AIR Close-up Technical Inspection (LOD 0) on S1
        LoadScenario(ScalabilityScenarioId.S1, ScalabilityRenderMode.AirHybridInstanced, false);
        EquipmentEntity pump = _hybridRenderer.CurrentManifest!.Equipments.First(e => e.Catalog.AssetKey == "pump_centrifugal_skid");
        Vec3D pp = pump.GetWorldBoundsCenter();
        _cameraController.SetCustomPose(new Vector3((float)pp.X, (float)pp.Y + 0.25f, (float)pp.Z), 28.0f, 20.0f, 4.8f, true);
        await SavePngAsync(targetDir, "air_closeup_lod0.png");

        // 2. S1 Intermediate Unit View (25 equipments)
        _cameraController.SetCustomPose(new Vector3(0f, 1.4f, 0f), 34.0f, 32.0f, 26.0f, true);
        await SavePngAsync(targetDir, "air_s1_25eq_unit.png");

        // 3. S2 Plant View Comparison (100 equipments): Tech Isolated vs Diorama Isolated vs AIR Hybrid
        LoadScenario(ScalabilityScenarioId.S2, ScalabilityRenderMode.TechnicalIsolated, false);
        _cameraController.SetCustomPose(new Vector3(0f, 1.5f, 0f), 34.0f, 34.0f, 46.0f, true);
        await SavePngAsync(targetDir, "compare_s2_tech_isolated.png");

        LoadScenario(ScalabilityScenarioId.S2, ScalabilityRenderMode.DioramaIsolated, false);
        _cameraController.SetCustomPose(new Vector3(0f, 1.5f, 0f), 34.0f, 34.0f, 46.0f, true);
        await SavePngAsync(targetDir, "compare_s2_diorama_isolated.png");

        LoadScenario(ScalabilityScenarioId.S2, ScalabilityRenderMode.AirHybridInstanced, false);
        _cameraController.SetCustomPose(new Vector3(0f, 1.5f, 0f), 34.0f, 34.0f, 46.0f, true);
        await SavePngAsync(targetDir, "compare_s2_air_hybrid.png");

        // Quality presets on S2 AIR Hybrid
        ApplyGraphicsPreset(GraphicsQualityPreset.Low);
        await SavePngAsync(targetDir, "air_s2_quality_low.png");
        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        await SavePngAsync(targetDir, "air_s2_quality_medium.png");
        ApplyGraphicsPreset(GraphicsQualityPreset.High);
        await SavePngAsync(targetDir, "air_s2_quality_high.png");
        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);

        // 4. S3 Industrial Complex (500 equipments) + LOD Diagnostic Color Overlay
        LoadScenario(ScalabilityScenarioId.S3, ScalabilityRenderMode.AirHybridInstanced, false);
        _cameraController.SetCustomPose(new Vector3(-18f, 1.8f, 12f), 36.0f, 34.0f, 62.0f, true);
        await SavePngAsync(targetDir, "air_s3_500eq_complex.png");

        LoadScenario(ScalabilityScenarioId.S3, ScalabilityRenderMode.AirHybridInstanced, true);
        _cameraController.SetCustomPose(new Vector3(-18f, 1.8f, 12f), 36.0f, 34.0f, 62.0f, true);
        await SavePngAsync(targetDir, "air_s3_500eq_lod_overlay.png");

        // 5. S4 Regional Mega-Complex (1,000 equipments)
        LoadScenario(ScalabilityScenarioId.S4, ScalabilityRenderMode.AirHybridInstanced, false);
        _cameraController.SetCustomPose(new Vector3(0f, 2.0f, 0f), 35.0f, 38.0f, 118.0f, true);
        await SavePngAsync(targetDir, "air_s4_1000eq_complex.png");

        // 6. Localized UI Captures (PT-BR & EN on S3 with Diagnostics & Selection Active!)
        LoadScenario(ScalabilityScenarioId.S3, ScalabilityRenderMode.AirHybridInstanced, false);
        _cameraController.SetCustomPose(new Vector3(-22f, 1.8f, 16f), 34.0f, 32.0f, 52.0f, true);
        _hybridRenderer.SelectEquipmentByIndex(2, _cameraController.Camera);
        _ui.SetUiVisible(true);
        _ui.SetDiagnosticsVisible(true);
        _ui.SetLanguage(UiLanguage.PtBr);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "air_ui_s3_ptbr.png");

        _ui.SetLanguage(UiLanguage.En);
        SyncUiHeader();
        UpdateTelemetryDisplay();
        await SavePngAsync(targetDir, "air_ui_s3_en.png");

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
        LoadScenario(ScalabilityScenarioId.S3, ScalabilityRenderMode.AirHybridInstanced, false);

        EquipmentEntity focusPump = _hybridRenderer.CurrentManifest!.Equipments.First(e => e.Catalog.AssetKey == "pump_centrifugal_skid");
        Vec3D p = focusPump.GetWorldBoundsCenter();
        Vector3 startTarget = new((float)p.X, (float)p.Y + 0.3f, (float)p.Z);
        Vector3 endTarget = new(0.0f, 1.6f, 0.0f);

        // 120 smooth frames = 4.0 seconds @ 30 FPS zooming continuously from 4.5m LOD0 close-up to 88m S3 complex view!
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

        GD.Print($"M11_FLYOVER_FRAMES=PASS ({totalFrames} frames -> {targetDir})");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    private static ScalabilityScenarioId ParseScenario(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "pilot" or "pilotm1" or "m1" => ScalabilityScenarioId.PilotM1,
        "s1" => ScalabilityScenarioId.S1,
        "s2" => ScalabilityScenarioId.S2,
        "s3" => ScalabilityScenarioId.S3,
        "s4" => ScalabilityScenarioId.S4,
        "s5" => ScalabilityScenarioId.S5,
        _ => ScalabilityScenarioId.S1
    };

    private static ScalabilityRenderMode ParseRenderMode(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "air_instanced" or "air" or "hybrid" => ScalabilityRenderMode.AirHybridInstanced,
        "air_lod" or "lod_nodes" => ScalabilityRenderMode.AirLodNodes,
        "tech" or "technical" or "a" => ScalabilityRenderMode.TechnicalIsolated,
        "diorama" or "b" => ScalabilityRenderMode.DioramaIsolated,
        _ => ScalabilityRenderMode.AirHybridInstanced
    };

    private static GraphicsQualityPreset ParseQuality(string raw) => raw.Trim().ToLowerInvariant() switch
    {
        "low" => GraphicsQualityPreset.Low,
        "high" => GraphicsQualityPreset.High,
        _ => GraphicsQualityPreset.Medium
    };

    private void RunHeadlessSmoke(int ticks, string? expectedDigest)
    {
        CommandResult result = _workspace.Execute(new StepSimulationCommand(ticks));
        if (!result.Succeeded)
        {
            GD.PrintErr("GODOT_SMOKE_STATUS=FAIL");
            GD.PrintErr($"GODOT_SMOKE_ERROR={result.ErrorCode}: {result.Message}");
            GetTree().Quit(1);
            return;
        }

        SimulationSummaryDto summary = _workspace.GetSummary();
        GD.Print("Industrial Empire — Godot 4 .NET M0 Integration Smoke");
        GD.Print($"GODOT_SMOKE_ENGINE={Engine.GetVersionInfo()["string"]}");
        GD.Print($"GODOT_SMOKE_FIXTURE={summary.FixtureLabel}");
        GD.Print($"GODOT_SMOKE_SEED={summary.RootSeed}");
        GD.Print($"GODOT_SMOKE_TICK={summary.Tick}");
        GD.Print($"GODOT_SMOKE_INVARIANTS={summary.InvariantsValid}");
        GD.Print($"GODOT_SMOKE_DIGEST={summary.CanonicalDigest}");

        if (!summary.InvariantsValid)
        {
            GD.PrintErr("GODOT_SMOKE_STATUS=FAIL (Domain invariants invalid)");
            GetTree().Quit(1);
            return;
        }

        if (!string.IsNullOrWhiteSpace(expectedDigest) &&
            !string.Equals(summary.CanonicalDigest, expectedDigest, StringComparison.OrdinalIgnoreCase))
        {
            GD.PrintErr($"GODOT_SMOKE_STATUS=FAIL (Digest mismatch: expected={expectedDigest} actual={summary.CanonicalDigest})");
            GetTree().Quit(1);
            return;
        }

        GD.Print("GODOT_SMOKE_STATUS=PASS");
        GetTree().Quit(0);
    }
}
