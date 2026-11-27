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

namespace IndustrialEmpire.Game;

/// <summary>
/// Main entry controller for Industrial Empire:
/// - Preserves M0 deterministic headless smoke mode (-- --smoke) without regression.
/// - Runs M1 Art & Technology Pilot interactively (Proposals A & B, graphics presets, camera, inspection).
/// - Supports automated reproducible Visual QA captures (-- --m1-capture) and sustained benchmarks (-- --m1-bench).
/// </summary>
public partial class Main : Control
{
    private SimulationWorkspaceService _workspace = null!;
    private PilotMaterialLibrary _materials = null!;
    private PilotStationBuilder _stationBuilder = null!;
    private Node3D _worldRoot = null!;
    private Node3D? _activeStationNode;
    private DirectionalLight3D _sunLight = null!;
    private WorldEnvironment _worldEnv = null!;
    private PilotCameraController _cameraController = null!;
    private PilotUiController _ui = null!;

    private VisualProposal _activeProposal = VisualProposal.TechnicalRealism;
    private GraphicsQualityPreset _activeQuality = GraphicsQualityPreset.Medium;
    private EquipmentInfo? _selectedEquipment;
    private bool _demoAnimationEnabled = true;
    private bool _scaleFigureVisible = true;
    private float _animTime;
    private double _telemetryTimer;
    private double _loadTimeMs;

    // Benchmark state
    private bool _benchMode;
    private bool _benchWarmupDone;
    private double _benchWarmupSec = 5.0;
    private double _benchDurationSec = 60.0;
    private double _benchElapsed;
    private string _benchOutPath = "";
    private bool _benchIncludeSwitch;
    private bool _benchSwitchedOnce;
    private readonly List<double> _benchFrameTimesMs = new();
    private double _benchPeakStaticRamMb;
    private double _benchPeakVideoMemMb;
    private int _benchDrawCallsSample;
    private int _benchPrimitivesSample;

    public override void _Ready()
    {
        Stopwatch swLoad = Stopwatch.StartNew();
        string[] userArgs = OS.GetCmdlineUserArgs();

        bool smokeMode = false;
        bool captureMode = false;
        bool captureSheetsMode = false;
        string captureOutDir = "";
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
                case "--m1-capture":
                    captureMode = true;
                    break;
                case "--m1-capture-sheets":
                    captureSheetsMode = true;
                    break;
                case "--out-dir" when i + 1 < userArgs.Length:
                    captureOutDir = userArgs[++i];
                    break;
                case "--m1-bench":
                    _benchMode = true;
                    break;
                case "--proposal" when i + 1 < userArgs.Length:
                    string p = userArgs[++i].Trim().ToLowerInvariant();
                    _activeProposal = p == "b" || p == "diorama" ? VisualProposal.StylizedDiorama : VisualProposal.TechnicalRealism;
                    break;
                case "--quality" when i + 1 < userArgs.Length:
                    string q = userArgs[++i].Trim().ToLowerInvariant();
                    _activeQuality = q switch
                    {
                        "low" => GraphicsQualityPreset.Low,
                        "high" => GraphicsQualityPreset.High,
                        _ => GraphicsQualityPreset.Medium
                    };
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
                case "--bench-switch":
                    _benchIncludeSwitch = true;
                    break;
            }
        }

        _workspace = SimulationWorkspaceService.CreateDefaultM0Workspace(seed);

        // Preserve M0 headless smoke gate untouched
        if (smokeMode)
        {
            RunHeadlessSmoke(ticks, expectedDigest);
            return;
        }

        // Advance M0 Core fixture slightly so live Core summary displays active state
        _workspace.Execute(new StepSimulationCommand(120));

        InitializePilotWorld();
        ApplyProposal(_activeProposal);
        ApplyGraphicsPreset(_activeQuality);
        swLoad.Stop();
        _loadTimeMs = swLoad.Elapsed.TotalMilliseconds;

        if (_benchMode)
        {
            // Disable VSync during benchmarks so real hardware ceiling & 1% low are measured accurately
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            _ui.SetUiVisible(true);
            _cameraController.BenchmarkSweepEnabled = true;
            GD.Print($"M1_BENCH_START proposal={_activeProposal} quality={_activeQuality} warmup={_benchWarmupSec}s duration={_benchDurationSec}s loadMs={_loadTimeMs:F1}");
            return;
        }

        if (captureMode)
        {
            _ = RunAutomatedVisualQaCapturesAsync(captureOutDir);
            return;
        }

        if (captureSheetsMode)
        {
            _ = RunAssetSheetCapturesAsync(captureOutDir);
        }
    }

    private void InitializePilotWorld()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        _materials = new PilotMaterialLibrary();
        _stationBuilder = new PilotStationBuilder(_materials);

        _worldRoot = new Node3D { Name = "PilotWorld3D" };
        AddChild(_worldRoot);

        _worldEnv = new WorldEnvironment { Name = "PilotEnvironment", Environment = new Godot.Environment() };
        _worldRoot.AddChild(_worldEnv);

        _sunLight = new DirectionalLight3D
        {
            Name = "PrimarySunLight",
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 45.0f,
            ShadowBias = 0.04f,
            ShadowNormalBias = 1.4f
        };
        _worldRoot.AddChild(_sunLight);

        _cameraController = new PilotCameraController { Name = "PilotCameraController" };
        _worldRoot.AddChild(_cameraController);
        _cameraController.SetPreset(CameraPreset.Isometric, immediate: true);

        _ui = new PilotUiController { Name = "PilotUiController" };
        AddChild(_ui);
        _ui.ProposalSelected += ApplyProposal;
        _ui.QualitySelected += ApplyGraphicsPreset;
        _ui.CameraPresetSelected += preset => _cameraController.SetPreset(preset, immediate: false);
        _ui.ScaleFigureToggled += visible =>
        {
            _scaleFigureVisible = visible;
            if (_stationBuilder.ScaleFigureNode is not null)
            {
                _stationBuilder.ScaleFigureNode.Visible = visible;
            }
        };
        _ui.DemoAnimToggled += enabled => _demoAnimationEnabled = enabled;
        _ui.StepCoreRequested += () =>
        {
            _workspace.Execute(new StepSimulationCommand(10));
            _ui.UpdateCoreSummary(_workspace.GetSummary());
        };
        _ui.UpdateCoreSummary(_workspace.GetSummary());
    }

    private void ApplyProposal(VisualProposal proposal)
    {
        _activeProposal = proposal;

        if (_activeStationNode is not null)
        {
            _activeStationNode.QueueFree();
            _worldRoot.RemoveChild(_activeStationNode);
            _activeStationNode = null;
        }

        _activeStationNode = _stationBuilder.BuildStation(proposal);
        _worldRoot.AddChild(_activeStationNode);
        if (_stationBuilder.ScaleFigureNode is not null)
        {
            _stationBuilder.ScaleFigureNode.Visible = _scaleFigureVisible;
        }

        // Preserve selected equipment by StableId across Proposal A / B toggles
        if (_selectedEquipment is not null)
        {
            _selectedEquipment = _stationBuilder.EquipmentCatalog.FirstOrDefault(e => e.StableId == _selectedEquipment.StableId);
            UpdateSelectionRing();
        }

        ConfigureLightingAndEnvironment(proposal);
        ApplyGraphicsPreset(_activeQuality);
        _ui.SyncState(_activeProposal, _activeQuality, _selectedEquipment);
    }

    private void ConfigureLightingAndEnvironment(VisualProposal proposal)
    {
        Godot.Environment env = _worldEnv.Environment;
        ProceduralSkyMaterial skyMat = new();

        if (proposal == VisualProposal.TechnicalRealism)
        {
            // Proposal A: Natural neutral industrial daylight (5600K), restrained saturation, crisp realistic sky
            skyMat.SkyTopColor = new Color("#5E7991");
            skyMat.SkyHorizonColor = new Color("#BAC6CF");
            skyMat.GroundBottomColor = new Color("#4E504C");
            skyMat.GroundHorizonColor = new Color("#91928B");
            skyMat.SunAngleMax = 24.0f;

            _sunLight.LightColor = new Color("#FFF6EA");
            _sunLight.LightEnergy = 1.85f;
            _sunLight.RotationDegrees = new Vector3(-42.0f, -38.0f, 0.0f);

            env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            env.AmbientLightSkyContribution = 0.78f;
            env.AmbientLightEnergy = 0.72f;
            env.TonemapMode = Godot.Environment.ToneMapper.Aces;
            env.TonemapExposure = 1.00f;
            env.AdjustmentEnabled = true;
            env.AdjustmentSaturation = 0.96f;
            env.AdjustmentContrast = 1.03f;
        }
        else
        {
            // Proposal B: Clean architectural diorama daylight (5200K warm key, cool sky shadow fill, crisp silhouette contrast)
            skyMat.SkyTopColor = new Color("#6588A3");
            skyMat.SkyHorizonColor = new Color("#C8D4DC");
            skyMat.GroundBottomColor = new Color("#635E55");
            skyMat.GroundHorizonColor = new Color("#A6A093");
            skyMat.SunAngleMax = 28.0f;

            _sunLight.LightColor = new Color("#FFF1DD");
            _sunLight.LightEnergy = 2.02f;
            _sunLight.RotationDegrees = new Vector3(-46.0f, -32.0f, 0.0f);

            env.AmbientLightSource = Godot.Environment.AmbientSource.Sky;
            env.AmbientLightSkyContribution = 0.86f;
            env.AmbientLightEnergy = 0.84f;
            env.TonemapMode = Godot.Environment.ToneMapper.Filmic;
            env.TonemapExposure = 1.04f;
            env.AdjustmentEnabled = true;
            env.AdjustmentSaturation = 1.02f; // Strictly restrained, never oversaturated
            env.AdjustmentContrast = 1.04f;
        }

        Sky sky = new() { SkyMaterial = skyMat };
        env.BackgroundMode = Godot.Environment.BGMode.Sky;
        env.Sky = sky;
        // Strictly NO exaggerated bloom, NO neon glow, NO volumetric fog overload on Intel Iris Xe
        env.GlowEnabled = false;
        env.SsrEnabled = false;
        env.SsilEnabled = false;
        env.VolumetricFogEnabled = false;
        // Subtle atmospheric distance fade for natural industrial valley depth
        env.FogEnabled = true;
        env.FogLightColor = proposal == VisualProposal.TechnicalRealism ? new Color("#B3C0C9") : new Color("#C2CFD8");
        env.FogDensity = 0.0045f;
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
        Viewport vp = GetViewport();
        Godot.Environment env = _worldEnv.Environment;
        string activeRenderer = GetActiveRendererName();
        bool supportsSsao = string.Equals(activeRenderer, "forward_plus", StringComparison.OrdinalIgnoreCase);

        switch (preset)
        {
            case GraphicsQualityPreset.Low:
                vp.Msaa3D = Viewport.Msaa.Disabled;
                vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Disabled;
                vp.Scaling3DScale = 0.85f;
                _sunLight.ShadowEnabled = true;
                _sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal;
                _sunLight.DirectionalShadowMaxDistance = 28.0f;
                if (supportsSsao) env.SsaoEnabled = false;
                break;

            case GraphicsQualityPreset.Medium:
                vp.Msaa3D = Viewport.Msaa.Disabled;
                vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
                vp.Scaling3DScale = 1.0f;
                _sunLight.ShadowEnabled = true;
                _sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits;
                _sunLight.DirectionalShadowMaxDistance = 38.0f;
                if (supportsSsao) env.SsaoEnabled = false;
                break;

            case GraphicsQualityPreset.High:
                vp.Msaa3D = Viewport.Msaa.Msaa2X;
                vp.ScreenSpaceAA = Viewport.ScreenSpaceAAEnum.Fxaa;
                vp.Scaling3DScale = 1.0f;
                _sunLight.ShadowEnabled = true;
                _sunLight.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits;
                _sunLight.DirectionalShadowMaxDistance = 52.0f;
                if (supportsSsao)
                {
                    env.SsaoEnabled = true;
                    env.SsaoRadius = 0.9f;
                    env.SsaoIntensity = 1.3f;
                }
                break;
        }

        _ui.SyncState(_activeProposal, _activeQuality, _selectedEquipment);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_benchMode)
        {
            return;
        }

        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            switch (key.Keycode)
            {
                case Key.Key1:
                    ApplyProposal(VisualProposal.TechnicalRealism);
                    break;
                case Key.Key2:
                    ApplyProposal(VisualProposal.StylizedDiorama);
                    break;
                case Key.F1:
                    ApplyGraphicsPreset(GraphicsQualityPreset.Low);
                    break;
                case Key.F2:
                    ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
                    break;
                case Key.F3:
                    ApplyGraphicsPreset(GraphicsQualityPreset.High);
                    break;
                case Key.H:
                    _ui.SetUiVisible(!_ui.GetChild<Control>(0).Visible);
                    break;
                case Key.R:
                    _cameraController.SetPreset(CameraPreset.Isometric, false);
                    break;
                case Key.Space:
                    _demoAnimationEnabled = !_demoAnimationEnabled;
                    break;
            }
        }
        else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
        {
            TrySelectEquipmentAtScreenPoint(mb.Position);
        }
    }

    private void TrySelectEquipmentAtScreenPoint(Vector2 screenPos)
    {
        Camera3D cam = _cameraController.Camera;
        Vector3 from = cam.ProjectRayOrigin(screenPos);
        Vector3 to = from + cam.ProjectRayNormal(screenPos) * 120.0f;

        PhysicsDirectSpaceState3D spaceState = _worldRoot.GetWorld3D().DirectSpaceState;
        PhysicsRayQueryParameters3D query = PhysicsRayQueryParameters3D.Create(from, to);
        Godot.Collections.Dictionary hit = spaceState.IntersectRay(query);

        if (hit.Count > 0 && hit.TryGetValue("collider", out Variant colliderVar) && colliderVar.AsGodotObject() is Node collider)
        {
            if (collider.HasMeta("equipment_id"))
            {
                string eqId = collider.GetMeta("equipment_id").AsString();
                _selectedEquipment = _stationBuilder.EquipmentCatalog.FirstOrDefault(e => e.StableId == eqId);
                UpdateSelectionRing();
                _ui.SyncState(_activeProposal, _activeQuality, _selectedEquipment);
                return;
            }
        }

        _selectedEquipment = null;
        UpdateSelectionRing();
        _ui.SyncState(_activeProposal, _activeQuality, null);
    }

    private void UpdateSelectionRing()
    {
        if (_stationBuilder.SelectionRing is null) return;
        if (_selectedEquipment is null)
        {
            _stationBuilder.SelectionRing.Visible = false;
            return;
        }

        _stationBuilder.SelectionRing.Visible = true;
        _stationBuilder.SelectionRing.Position = new Vector3(_selectedEquipment.FocusPoint.X, 0.04f, _selectedEquipment.FocusPoint.Z);
        float radius = _selectedEquipment.Family.Contains("Tank") ? 1.65f : _selectedEquipment.Family.Contains("Pump") ? 1.25f : 0.85f;
        _stationBuilder.SelectionRing.Scale = new Vector3(radius, 1.0f, radius);
    }

    public override void _Process(double delta)
    {
        if (_worldRoot is null) return;

        // Demonstrative operational animations (explicitly non-physical visual pilot indicators)
        if (_demoAnimationEnabled)
        {
            _animTime += (float)delta;
            foreach (Node3D rotor in _stationBuilder.PumpRotors)
            {
                rotor.RotateX((float)delta * 14.0f);
            }
            for (int i = 0; i < _stationBuilder.GaugeNeedles.Count; i++)
            {
                float targetAngle = i == 0 ? -0.45f : 0.35f; // Suction lower pressure vs discharge higher pressure
                float microOsc = MathF.Sin(_animTime * 2.8f + i * 1.4f) * 0.05f;
                _stationBuilder.GaugeNeedles[i].Rotation = new Vector3(0.0f, 0.0f, targetAngle + microOsc);
            }
            foreach (Node3D wheel in _stationBuilder.ValveHandwheels)
            {
                // Subtle slow demonstration quarter-turn oscillation only if valve is inspected
                if (_selectedEquipment is not null && _selectedEquipment.Family.Contains("Valve"))
                {
                    wheel.Rotation = new Vector3(0.0f, MathF.Sin(_animTime * 1.2f) * 0.35f, 0.0f);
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
        string renderer = GetActiveRendererName();
        Vector2I vpSize = (Vector2I)GetViewport().GetVisibleRect().Size;

        _ui.UpdatePerformanceTelemetry(
            fps, ftMs, drawCalls, primitives, ramMb, renderer, vpSize,
            _materials.GetMaterialCount(_activeProposal));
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
            }
            return;
        }

        double ftMs = delta * 1000.0;
        if (ftMs > 0.01 && ftMs < 10000.0)
        {
            _benchFrameTimesMs.Add(ftMs);
        }

        if (_benchIncludeSwitch && !_benchSwitchedOnce && _benchElapsed >= _benchDurationSec * 0.5)
        {
            _benchSwitchedOnce = true;
            VisualProposal next = _activeProposal == VisualProposal.TechnicalRealism
                ? VisualProposal.StylizedDiorama
                : VisualProposal.TechnicalRealism;
            ApplyProposal(next);
        }

        if (_benchFrameTimesMs.Count % 20 == 1)
        {
            Rid vpRid = GetViewport().GetViewportRid();
            _benchDrawCallsSample = (int)RenderingServer.ViewportGetRenderInfo(vpRid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
            _benchPrimitivesSample = (int)RenderingServer.ViewportGetRenderInfo(vpRid, RenderingServer.ViewportRenderInfoType.Visible, RenderingServer.ViewportRenderInfo.PrimitivesInFrame);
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
        // 1% low FPS = average of slowest 1% frame times converted to FPS
        int worst1Count = Math.Max(1, (int)Math.Ceiling(n * 0.01));
        double worst1AvgFt = n > 0 ? sorted.Skip(n - worst1Count).Average() : 0.0;

        double avgFps = avgFt > 0.001 ? 1000.0 / avgFt : 0.0;
        double medFps = medFt > 0.001 ? 1000.0 / medFt : 0.0;
        double low1Fps = worst1AvgFt > 0.001 ? 1000.0 / worst1AvgFt : 0.0;

        Vector2I vpSize = (Vector2I)GetViewport().GetVisibleRect().Size;
        string rendererMethod = GetActiveRendererName();
        string adapter = RenderingServer.GetVideoAdapterName();

        var report = new
        {
            timestampUtc = DateTime.UtcNow.ToString("O"),
            engineVersion = Engine.GetVersionInfo()["string"].AsString(),
            gpuAdapter = adapter,
            rendererMethod,
            proposal = _activeProposal.ToString(),
            qualityPreset = _activeQuality.ToString(),
            resolution = $"{vpSize.X}x{vpSize.Y}",
            warmupSeconds = _benchWarmupSec,
            measuredSeconds = Math.Round(_benchElapsed, 2),
            framesMeasured = n,
            loadTimeMs = Math.Round(_loadTimeMs, 2),
            avgFps = Math.Round(avgFps, 2),
            medianFps = Math.Round(medFps, 2),
            low1PercentFps = Math.Round(low1Fps, 2),
            avgFrameTimeMs = Math.Round(avgFt, 3),
            medianFrameTimeMs = Math.Round(medFt, 3),
            p95FrameTimeMs = Math.Round(p95Ft, 3),
            p99FrameTimeMs = Math.Round(p99Ft, 3),
            drawCalls = _benchDrawCallsSample,
            primitivesTriangles = _benchPrimitivesSample,
            sceneMaterials = _materials.GetMaterialCount(_activeProposal),
            staticRamMb = Math.Round(_benchPeakStaticRamMb, 2),
            videoMemMb = Math.Round(_benchPeakVideoMemMb, 2),
            processWorkingSetMb = Math.Round(System.Environment.WorkingSet / (1024.0 * 1024.0), 2),
            includedProposalSwitch = _benchIncludeSwitch
        };

        string json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        if (!string.IsNullOrWhiteSpace(_benchOutPath))
        {
            string full = Path.GetFullPath(_benchOutPath);
            string? dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(full, json);
        }

        GD.Print($"M1_BENCH_RESULT avgFps={report.avgFps} medFps={report.medianFps} low1Fps={report.low1PercentFps} drawCalls={report.drawCalls} tris={report.primitivesTriangles} res={report.resolution}");
        GD.Print("M1_BENCH_STATUS=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    private async Task WaitRenderFrames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task SaveScreenshotAsync(string dir, string filename)
    {
        await WaitRenderFrames(6);
        Image img = GetViewport().GetTexture().GetImage();
        string full = Path.Combine(dir, filename);
        Error err = img.SavePng(full);
        if (err != Error.Ok)
        {
            GD.PrintErr($"Failed to save screenshot '{full}': {err}");
        }
        else
        {
            GD.Print($"CAPTURED: {full} ({img.GetWidth()}x{img.GetHeight()})");
        }
    }

    private async Task RunAutomatedVisualQaCapturesAsync(string outDir)
    {
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "reports", "visual_qa"))
            : Path.GetFullPath(outDir);
        Directory.CreateDirectory(targetDir);

        _demoAnimationEnabled = false;
        ApplyGraphicsPreset(GraphicsQualityPreset.High);

        // 1. Proposal A — Clean Scene Captures (no UI)
        _ui.SetUiVisible(false);
        ApplyProposal(VisualProposal.TechnicalRealism);
        _cameraController.SetPreset(CameraPreset.Isometric, true);
        await SaveScreenshotAsync(targetDir, "proposal_a_isometric.png");
        _cameraController.SetPreset(CameraPreset.PumpCloseup, true);
        await SaveScreenshotAsync(targetDir, "proposal_a_pump_closeup.png");
        _cameraController.SetPreset(CameraPreset.PanelAndGauges, true);
        await SaveScreenshotAsync(targetDir, "proposal_a_panel_gauges.png");
        _cameraController.SetPreset(CameraPreset.Overview, true);
        await SaveScreenshotAsync(targetDir, "proposal_a_overview.png");

        // 2. Proposal B — Exact same cameras (no UI)
        ApplyProposal(VisualProposal.StylizedDiorama);
        _cameraController.SetPreset(CameraPreset.Isometric, true);
        await SaveScreenshotAsync(targetDir, "proposal_b_isometric.png");
        _cameraController.SetPreset(CameraPreset.PumpCloseup, true);
        await SaveScreenshotAsync(targetDir, "proposal_b_pump_closeup.png");
        _cameraController.SetPreset(CameraPreset.PanelAndGauges, true);
        await SaveScreenshotAsync(targetDir, "proposal_b_panel_gauges.png");
        _cameraController.SetPreset(CameraPreset.Overview, true);
        await SaveScreenshotAsync(targetDir, "proposal_b_overview.png");

        // 3. UI Captures (PT-BR on Proposal A with Pump selected; EN on Proposal B with Tank selected)
        _ui.SetUiVisible(true);
        ApplyProposal(VisualProposal.TechnicalRealism);
        _cameraController.SetPreset(CameraPreset.Isometric, true);
        _selectedEquipment = _stationBuilder.EquipmentCatalog.FirstOrDefault(e => e.StableId == "est_vm01.pump.p01");
        UpdateSelectionRing();
        _ui.SetLanguage(UiLanguage.PtBr);
        _ui.SyncState(_activeProposal, _activeQuality, _selectedEquipment);
        UpdateTelemetryDisplay();
        await SaveScreenshotAsync(targetDir, "ui_proposal_a_ptbr.png");

        ApplyProposal(VisualProposal.StylizedDiorama);
        _selectedEquipment = _stationBuilder.EquipmentCatalog.FirstOrDefault(e => e.StableId == "est_vm01.tank.tk01");
        UpdateSelectionRing();
        _ui.SetLanguage(UiLanguage.En);
        _ui.SyncState(_activeProposal, _activeQuality, _selectedEquipment);
        UpdateTelemetryDisplay();
        await SaveScreenshotAsync(targetDir, "ui_proposal_b_en.png");

        // 4. Graphics Preset Comparisons (Low, Medium, High on Proposal A Isometric)
        _ui.SetUiVisible(false);
        _selectedEquipment = null;
        UpdateSelectionRing();
        ApplyProposal(VisualProposal.TechnicalRealism);
        _cameraController.SetPreset(CameraPreset.Isometric, true);
        ApplyGraphicsPreset(GraphicsQualityPreset.Low);
        await SaveScreenshotAsync(targetDir, "quality_low_proposal_a.png");
        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        await SaveScreenshotAsync(targetDir, "quality_medium_proposal_a.png");
        ApplyGraphicsPreset(GraphicsQualityPreset.High);
        await SaveScreenshotAsync(targetDir, "quality_high_proposal_a.png");

        GD.Print("M1_VISUAL_QA_CAPTURE=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    private async Task RunAssetSheetCapturesAsync(string outDir)
    {
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", "..", "reports", "visual_qa", "asset_sheets"))
            : Path.GetFullPath(outDir);
        Directory.CreateDirectory(targetDir);

        _ui.SetUiVisible(false);
        _demoAnimationEnabled = false;
        ApplyGraphicsPreset(GraphicsQualityPreset.High);
        ConfigureLightingAndEnvironment(VisualProposal.TechnicalRealism);

        var heroAssets = new (string Asset, string OutName, Vector3 Target, float Dist, string? SignOverride)[]
        {
            ("tank_vertical_20m3", "sheet_tank_vertical_20m3.png", new Vector3(0f, 2.35f, 0f), 9.6f, null),
            ("pump_centrifugal_skid", "sheet_pump_centrifugal_skid.png", new Vector3(0.05f, 0.58f, 0f), 3.3f, null),
            ("valve_gate_dn150", "sheet_valve_gate_dn150.png", new Vector3(0f, 0.25f, 0f), 1.6f, null),
            ("electrical_panel_mcc", "sheet_electrical_panel_mcc.png", new Vector3(0f, 0.95f, 0f), 3.4f, null),
            ("catwalk_platform_module", "sheet_catwalk_platform_module.png", new Vector3(0.5f, 1.15f, 0f), 6.5f, null),
            ("instrument_pressure_gauge", "sheet_instrument_pressure_gauge.png", new Vector3(0f, 0.22f, 0f), 0.72f, "mat_gauge_dial"),
        };

        foreach (var item in heroAssets)
        {
            if (_activeStationNode is not null)
            {
                _activeStationNode.QueueFree();
                _worldRoot.RemoveChild(_activeStationNode);
            }

            _activeStationNode = _stationBuilder.BuildSingleAssetShowcase(item.Asset, VisualProposal.TechnicalRealism, item.SignOverride);
            _worldRoot.AddChild(_activeStationNode);
            _cameraController.SetCustomPose(item.Target, 32.0f, 24.0f, item.Dist, immediate: true);
            await SaveScreenshotAsync(targetDir, item.OutName);
        }

        GD.Print("M1_ASSET_SHEETS_CAPTURE=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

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
