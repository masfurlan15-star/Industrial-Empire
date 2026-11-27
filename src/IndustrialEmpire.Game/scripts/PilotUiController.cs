using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Game;

/// <summary>
/// Clean, restrained industrial 2D UI for M2 Industrial Simulation Core (v0.3.0) + M1.1 AIR Visual Demo:
/// - PT-BR / EN localization
/// - Clear separation between Live ISC Hydraulics (H01-H12, Live S1-S3) and M1.1 Visual Demo mode
/// - Time engine controls (Play/Pause, +1 Tick, 1x/2x/5x/10x, Reset, Save/Load)
/// - Operational commands (Pump ON/OFF, Power ON/OFF, Speed, Valve Opening, Demand, Fault)
/// - Physical data overlays (Natural AIR, Flow, Pressure, Level, Energy)
/// - Real-time Inspector, Solver Convergence, Mass Conservation Audit, History & Alarms.
/// </summary>
public partial class PilotUiController : CanvasLayer
{
    // Mode & M2 Physics Events
    public event Action<bool>? PhysicsModeToggled;
    public event Action<HydraulicScenarioId>? HydraulicScenarioSelected;
    public event Action<bool>? SimPausedToggled;
    public event Action? SimSingleStepRequested;
    public event Action<double>? SimSpeedSelected;
    public event Action? SimResetRequested;
    public event Action? SimSaveRequested;
    public event Action? SimLoadRequested;
    public event Action<HydraulicVisualOverlayMode>? DataOverlaySelected;

    // Operational Command Events
    public event Action? TogglePrimaryPumpRequested;
    public event Action? TogglePrimaryPumpPowerRequested;
    public event Action<double>? PumpSpeedChanged;
    public event Action<double>? ValveOpeningChanged;
    public event Action<double>? DemandFractionChanged;
    public event Action? ToggleFaultRequested;

    // M1.1 Visual Demo & Camera Events (preserved)
    public event Action<ScalabilityScenarioId>? ScenarioSelected;
    public event Action<ScalabilityRenderMode>? RenderModeSelected;
    public event Action<GraphicsQualityPreset>? QualitySelected;
    public event Action<int>? CameraQuickViewRequested;
    public event Action<int>? SectorStepRequested;
    public event Action<bool>? ScaleFigureToggled;
    public event Action<bool>? DemoAnimToggled;
    public event Action<bool>? LodOverlayToggled;
    public event Action<bool>? StateStressToggled;
    public event Action? StepCoreRequested;

    private UiLanguage _lang = UiLanguage.PtBr;
    private bool _physicsMode = true;
    private HydraulicScenarioId _activeHydScenario = HydraulicScenarioId.H04_PumpSystemCurve;
    private HydraulicVisualOverlayMode _activeOverlay = HydraulicVisualOverlayMode.None;
    private bool _simPaused;
    private double _simSpeed = 1.0;

    private ScalabilityScenarioId _activeScenario = ScalabilityScenarioId.S1;
    private ScalabilityRenderMode _activeMode = ScalabilityRenderMode.AirHybridInstanced;
    private GraphicsQualityPreset _activeQuality = GraphicsQualityPreset.Medium;
    private EquipmentEntity? _selectedEquipment;
    private string _activeSectorLabel = "SEC-01";
    private bool _diagVisible;
    private string _lastInspectorPhysicsBlock = "";
    private string _statusToast = "";

    private Control _root = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private Label _scenarioHeaderLabel = null!;
    private Label _noticeLabel = null!;
    private Label _hintLabel = null!;

    // Mode containers
    private VBoxContainer _m2LeftSection = null!;
    private VBoxContainer _demoLeftSection = null!;
    private VBoxContainer _m2RightSection = null!;
    private VBoxContainer _demoRightSection = null!;

    // Left Dock Headers & Buttons
    private Label _secSimMode = null!;
    private Button _btnModePhysics = null!;
    private Button _btnModeDemo = null!;
    private Label _secM2Scen = null!;
    private OptionButton _m2ScenarioDropdown = null!;
    private Label _secTime = null!;
    private Button _btnPlayPause = null!;
    private Button _btnStep1 = null!;
    private Button _btnReset = null!;
    private Button _btnSave = null!;
    private Button _btnLoad = null!;
    private Button[] _speedBtns = Array.Empty<Button>();

    private Label _secOverlays = null!;
    private Button[] _overlayBtns = Array.Empty<Button>();

    private Label _secControls = null!;
    private Button _btnPumpToggle = null!;
    private Button _btnPowerToggle = null!;
    private Label _lblSpeed = null!;
    private HSlider _sldSpeed = null!;
    private Label _lblValve = null!;
    private HSlider _sldValve = null!;
    private Label _lblDemand = null!;
    private HSlider _sldDemand = null!;
    private Button _btnFaultToggle = null!;

    private Label _secScenario = null!;
    private Label _secRenderMode = null!;
    private Label _secGraphics = null!;
    private Label _secNav = null!;
    private Label _sectorLabel = null!;
    private Label _secInspector = null!;
    private Label _inspectorBody = null!;
    private Label _secPhysics = null!;
    private Label _physicsBody = null!;
    private Label _secHistory = null!;
    private Label _historyBody = null!;
    private Label _secCore = null!;
    private Label _coreBody = null!;
    private Label _secPerf = null!;
    private Label _perfBody = null!;
    private Label _secDiag = null!;
    private Label _diagBody = null!;
    private PanelContainer _diagPanel = null!;

    private Button[] _scenarioBtns = Array.Empty<Button>();
    private Button[] _modeBtns = Array.Empty<Button>();
    private Button _btnLow = null!;
    private Button _btnMed = null!;
    private Button _btnHigh = null!;
    private Button _btnCamIso = null!;
    private Button _btnCamClose = null!;
    private Button _btnCamOver = null!;
    private Button _btnSecPrev = null!;
    private Button _btnSecNext = null!;
    private CheckButton _chkScale = null!;
    private CheckButton _chkAnim = null!;
    private CheckButton _chkDiag = null!;
    private CheckButton _chkLodOverlay = null!;
    private CheckButton _chkStateStress = null!;
    private Button _btnStepCore = null!;
    private Button _btnLang = null!;

    private StyleBoxFlat _panelStyle = null!;
    private StyleBoxFlat _headerStyle = null!;
    private StyleBoxFlat _btnNormal = null!;
    private StyleBoxFlat _btnActive = null!;
    private StyleBoxFlat _btnHover = null!;

    private static readonly HydraulicScenarioId[] AllM2ScenarioIds =
    {
        HydraulicScenarioId.H01_TankMassBalance,
        HydraulicScenarioId.H02_TankToTankGravity,
        HydraulicScenarioId.H03_TwoReservoirsPipe,
        HydraulicScenarioId.H04_PumpSystemCurve,
        HydraulicScenarioId.H05_ParallelPumps,
        HydraulicScenarioId.H06_ValveThrottleShutoff,
        HydraulicScenarioId.H07_BranchedNetwork,
        HydraulicScenarioId.H08_RecirculationLoop,
        HydraulicScenarioId.H09_EmptyFullOverflow,
        HydraulicScenarioId.H10_DisconnectedDiagnostics,
        HydraulicScenarioId.H11_MultipleIndependentNetworks,
        HydraulicScenarioId.H12_MultiFacilitySharedHeader,
        HydraulicScenarioId.LiveComplex_S1_25Eq,
        HydraulicScenarioId.LiveComplex_S2_100Eq,
        HydraulicScenarioId.LiveComplex_S3_500Eq
    };

    private static readonly string[] AllM2ScenarioLabels =
    {
        "H01 — Tank Mass Balance",
        "H02 — Tank-to-Tank Gravity",
        "H03 — Two Reservoirs Pipe",
        "H04 — Pump & System Curve",
        "H05 — Parallel Pumps",
        "H06 — Valve Throttle & Shutoff",
        "H07 — Branched Network (PDA)",
        "H08 — Recirculation Loop",
        "H09 — Empty/Full & Overflow",
        "H10 — Disconnected Diagnostics",
        "H11 — Multi Independent Nets",
        "H12 — Multi Facility + Shared",
        "Live S1 — 25 Eq Physics",
        "Live S2 — 100 Eq Physics",
        "Live S3 — 500 Eq Physics"
    };

    public override void _Ready()
    {
        BuildStyles();
        BuildLayout();
        ApplyLocalization();
        UpdateHighlights();
    }

    public void SetUiVisible(bool visible)
    {
        if (_root is not null) _root.Visible = visible;
    }

    public bool IsUiVisible => _root is not null && _root.Visible;

    public UiLanguage CurrentLanguage => _lang;

    public void SetLanguage(UiLanguage lang)
    {
        _lang = lang;
        ApplyLocalization();
    }

    public void SetStatusToast(string msg)
    {
        _statusToast = msg;
    }

    public void SetDiagnosticsVisible(bool visible)
    {
        _diagVisible = visible;
        if (_diagPanel is not null) _diagPanel.Visible = visible;
        if (_chkDiag is not null && _chkDiag.ButtonPressed != visible) _chkDiag.SetPressedNoSignal(visible);
    }

    public void SyncState(
        bool physicsMode,
        HydraulicScenarioId hydScenario,
        HydraulicVisualOverlayMode overlayMode,
        bool simPaused,
        double simSpeed,
        ScalabilityScenarioId scenario,
        ScalabilityRenderMode mode,
        GraphicsQualityPreset quality,
        EquipmentEntity? selected,
        string scenarioTitle,
        string sectorTitle,
        bool lodOverlay,
        bool stateStress)
    {
        _physicsMode = physicsMode;
        _activeHydScenario = hydScenario;
        _activeOverlay = overlayMode;
        _simPaused = simPaused;
        _simSpeed = simSpeed;
        _activeScenario = scenario;
        _activeMode = mode;
        _activeQuality = quality;
        _selectedEquipment = selected;
        _activeSectorLabel = sectorTitle;

        if (_scenarioHeaderLabel is not null) _scenarioHeaderLabel.Text = scenarioTitle;
        if (_chkLodOverlay is not null) _chkLodOverlay.SetPressedNoSignal(lodOverlay);
        if (_chkStateStress is not null) _chkStateStress.SetPressedNoSignal(stateStress);

        if (_m2LeftSection is not null) _m2LeftSection.Visible = physicsMode;
        if (_demoLeftSection is not null) _demoLeftSection.Visible = !physicsMode;
        if (_m2RightSection is not null) _m2RightSection.Visible = physicsMode;
        if (_demoRightSection is not null) _demoRightSection.Visible = !physicsMode;

        if (_m2ScenarioDropdown is not null)
        {
            int idx = Array.IndexOf(AllM2ScenarioIds, hydScenario);
            if (idx >= 0 && _m2ScenarioDropdown.Selected != idx)
            {
                _m2ScenarioDropdown.Selected = idx;
            }
        }

        ApplyLocalization();
        UpdateHighlights();
    }

    public void SyncControlSliders(double pumpSpeed, double valveOpening, double demandM3h)
    {
        if (_sldSpeed is not null) _sldSpeed.SetValueNoSignal(Math.Clamp(pumpSpeed * 100.0, 25.0, 120.0));
        if (_sldValve is not null) _sldValve.SetValueNoSignal(Math.Clamp(valveOpening * 100.0, 0.0, 100.0));
        if (_sldDemand is not null) _sldDemand.SetValueNoSignal(Math.Clamp(demandM3h, 0.0, 140.0));
        UpdateSliderLabels();
    }

    public void UpdatePhysicsDisplay(
        HydraulicScenarioBundle bundle,
        IReadOnlyDictionary<string, HydraulicStepResult> latestResults,
        IReadOnlyList<(double TimeS, double FlowM3h, double PressBar, double LevelPct, double PowerKw)> history,
        double lastPhysicsTickMs)
    {
        if (_physicsBody is null || latestResults.Count == 0) return;

        bool allConv = true;
        bool allCons = true;
        int totalIters = 0;
        double maxRes = 0.0;
        double maxMassErr = 0.0;
        double totalElecKw = 0.0;
        double totalHydKw = 0.0;
        double totalFlowM3h = 0.0;
        List<HydraulicAlarm> allAlarms = new();

        foreach (HydraulicStepResult r in latestResults.Values)
        {
            if (!r.Converged) allConv = false;
            if (!r.Audit.MassConservedWithinTolerance) allCons = false;
            totalIters += r.TotalGgaIterations;
            if (r.Audit.MaxLocalNodeResidualM3s > maxRes) maxRes = r.Audit.MaxLocalNodeResidualM3s;
            if (Math.Abs(r.Audit.CumulativeMassBalanceErrorM3) > maxMassErr) maxMassErr = Math.Abs(r.Audit.CumulativeMassBalanceErrorM3);
            totalElecKw += UnitConversions.WattsToKilowatts(r.Audit.TotalElectricalPowerW);
            totalHydKw += UnitConversions.WattsToKilowatts(r.Audit.TotalHydraulicPowerW);
            if (r.Links.Count > 0) totalFlowM3h += Math.Abs(UnitConversions.FlowM3sToM3h(r.Links[0].FlowRateM3s));
            allAlarms.AddRange(r.Alarms);
        }

        string convTxt = allConv ? "CONVERGED" : "HALTED / FAIL";
        string consTxt = allCons ? "OK" : "VIOLATION";
        _physicsBody.Text =
            $"Tick: {bundle.Engine.Clock.Tick} ({bundle.Engine.Clock.ElapsedSeconds:F1} s • {_simSpeed:F0}×) | {convTxt}\n" +
            $"Nets: {bundle.Engine.Networks.Count} | Nodes: {bundle.TotalHydraulicNodes} | Links: {bundle.TotalHydraulicLinks}\n" +
            $"GGA Iters: {totalIters} | Solve: {lastPhysicsTickMs:F2} ms\n" +
            $"Mass Audit: {consTxt} (err {maxMassErr:E1} m³ | res {maxRes:E1})\n" +
            $"Power: Elec {totalElecKw:F2} kW | Hyd {totalHydKw:F2} kW";

        if (!string.IsNullOrEmpty(_statusToast))
        {
            _physicsBody.Text += $"\n[{_statusToast}]";
        }

        // Build compact time history + alarms block
        StringBuilder hb = new();
        if (history.Count > 0)
        {
            var latest = history[^1];
            hb.Append($"Q: {latest.FlowM3h:F1} m³/h | P: {latest.PressBar:F2} bar | Lvl: {latest.LevelPct:F0}% | {latest.PowerKw:F1} kW\n");
            int start = Math.Max(0, history.Count - 4);
            hb.Append("Trend (t/Q/Lvl): ");
            for (int i = start; i < history.Count; i++)
            {
                if (i > start) hb.Append(" → ");
                hb.Append($"{history[i].TimeS:F0}s:{history[i].FlowM3h:F0}/{history[i].LevelPct:F0}%");
            }
            hb.Append('\n');
        }

        if (allAlarms.Count == 0)
        {
            hb.Append(_lang == UiLanguage.PtBr ? "Alarmes: Nenhum alarme ativo." : "Alarms: No active alarms.");
        }
        else
        {
            string lbl = _lang == UiLanguage.PtBr ? "Alarmes" : "Alarms";
            hb.Append($"{lbl} ({allAlarms.Count}): ");
            int shown = Math.Min(3, allAlarms.Count);
            for (int i = 0; i < shown; i++)
            {
                hb.Append($"\n• [{allAlarms[i].Severity}] {allAlarms[i].Code} ({allAlarms[i].EntityId})");
            }
        }
        _historyBody.Text = hb.ToString();

        // Update selected equipment live physical measurements
        _lastInspectorPhysicsBlock = BuildSelectedEquipmentPhysicsText(bundle, latestResults);
        RefreshInspectorBody();
    }

    private string BuildSelectedEquipmentPhysicsText(
        HydraulicScenarioBundle bundle,
        IReadOnlyDictionary<string, HydraulicStepResult> results)
    {
        if (_selectedEquipment is null) return "";
        if (!bundle.BindingsByEquipmentId.TryGetValue(_selectedEquipment.Id.Value, out EquipmentHydraulicBinding? bind))
        {
            return _lang == UiLanguage.PtBr ? "\n(Equipamento estrutural/auxiliar sem nó hidráulico)" : "\n(Structural/auxiliary item without hydraulic node)";
        }

        if (!results.TryGetValue(bind.NetworkId, out HydraulicStepResult? r)) return "";
        StringBuilder sb = new();
        sb.Append($"\n[ISC {bind.NetworkId}]");

        if (bind.HydraulicNodeId is not null)
        {
            HydraulicTankResult? tk = r.Tanks.FirstOrDefault(t => t.NodeId == bind.HydraulicNodeId);
            if (tk is not null)
            {
                sb.Append($"\nTank {tk.NodeId}: {tk.VolumeM3:F2}/{tk.CapacityM3:F1} m³ ({tk.FillFraction * 100:F1}%)");
                sb.Append($"\nLevel: {tk.LevelM:F2} m | Net Q: {UnitConversions.FlowM3sToM3h(tk.NetInflowM3s):+0.0;-0.0} m³/h");
                if (tk.CumulativeOverflowVolumeM3 > 1e-6)
                    sb.Append($"\nOverflow Cum.: {tk.CumulativeOverflowVolumeM3:F3} m³");
            }

            HydraulicNodeResult? nd = r.Nodes.FirstOrDefault(n => n.NodeId == bind.HydraulicNodeId);
            if (nd is not null)
            {
                sb.Append($"\nHead: {nd.HydraulicHeadM:F2} m | P: {UnitConversions.PaToBar(nd.GaugePressurePa):F2} bar(g)");
                if (nd.RequestedDemandM3s > 0)
                    sb.Append($"\nDemand: {UnitConversions.FlowM3sToM3h(nd.DeliveredDemandM3s):F1}/{UnitConversions.FlowM3sToM3h(nd.RequestedDemandM3s):F1} m³/h");
            }
        }

        if (bind.HydraulicLinkId is not null)
        {
            HydraulicLinkResult? lk = r.Links.FirstOrDefault(l => l.LinkId == bind.HydraulicLinkId);
            if (lk is not null)
            {
                sb.Append($"\nLink {lk.LinkId}: Q={UnitConversions.FlowM3sToM3h(lk.FlowRateM3s):F1} m³/h ({lk.MeanVelocityMps:F2} m/s)");
                if (lk.Kind == HydraulicLinkKind.Pump)
                {
                    sb.Append($"\nH_pump: {lk.PumpHeadGainM:F2} m | η: {lk.EfficiencyFraction * 100:F0}%");
                    sb.Append($"\nElec: {UnitConversions.WattsToKilowatts(lk.ElectricalPowerW):F2} kW | Hyd: {UnitConversions.WattsToKilowatts(lk.HydraulicPowerW):F2} kW");
                }
                else
                {
                    sb.Append($"\nΔH: {lk.HeadLossM:F2} m | Open: {(lk.IsTopologicallyOpen ? "YES" : "CLOSED")}");
                }
            }
        }

        return sb.ToString();
    }

    public void UpdateCoreSummary(SimulationSummaryDto summary)
    {
        if (_coreBody is null) return;
        _coreBody.Text =
            $"Seed: {summary.RootSeed} | Tick: {summary.Tick} | Inv: {(summary.InvariantsValid ? "OK" : "FAIL")}\n" +
            $"Digest: {summary.CanonicalDigest[..16]}…";
    }

    public void UpdateTelemetry(
        double fps,
        double frameTimeMs,
        int drawCalls,
        int primitives,
        double staticRamMb,
        double vramMb,
        string rendererName,
        Vector2I viewportSize,
        HybridRenderStats stats)
    {
        if (_perfBody is null) return;
        _perfBody.Text =
            $"FPS: {fps.ToString("F1", CultureInfo.InvariantCulture)} ({frameTimeMs.ToString("F1", CultureInfo.InvariantCulture)} ms)\n" +
            $"Draws: {drawCalls} | Tris: {primitives:N0} | Eq: {stats.EquipmentCount:N0}\n" +
            $"RAM: {staticRamMb.ToString("F1", CultureInfo.InvariantCulture)} MB | VRAM: {vramMb.ToString("F0", CultureInfo.InvariantCulture)} MB\n" +
            $"{rendererName} | {viewportSize.X}×{viewportSize.Y}";

        if (_diagBody is not null)
        {
            _diagBody.Text =
                $"LOD0: {stats.Lod0Count} | LOD1: {stats.Lod1Count} | LOD2: {stats.Lod2Count} | LOD3: {stats.Lod3Count}\n" +
                $"LOD0 Nodes: {stats.ActiveLod0Nodes} | MultiMesh Batches: {stats.ActiveMultiMeshBatches}\n" +
                $"LOD Eval: {stats.LodEvalMs.ToString("F2", CultureInfo.InvariantCulture)} ms (Δ {stats.LodTransitionsLastPass})\n" +
                $"Sim/Driver: {stats.StateDriverMs.ToString("F2", CultureInfo.InvariantCulture)} ms | Visual Sync: {stats.VisualSyncMs.ToString("F2", CultureInfo.InvariantCulture)} ms";
        }
    }

    private void BuildStyles()
    {
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.17f, 0.19f, 0.91f),
            BorderColor = new Color(0.35f, 0.41f, 0.45f, 0.85f),
            BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3, CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3,
            ContentMarginLeft = 9, ContentMarginTop = 7, ContentMarginRight = 9, ContentMarginBottom = 7
        };

        _headerStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.12f, 0.15f, 0.17f, 0.95f),
            BorderColor = new Color(0.28f, 0.39f, 0.46f, 0.95f),
            BorderWidthBottom = 2,
            ContentMarginLeft = 14, ContentMarginTop = 6, ContentMarginRight = 14, ContentMarginBottom = 6
        };

        _btnNormal = MakeBtnStyle(new Color("#272E33"), new Color("#48535B"));
        _btnHover = MakeBtnStyle(new Color("#323C43"), new Color("#6B7B86"));
        _btnActive = MakeBtnStyle(new Color("#345B70"), new Color("#C49B4E"));
    }

    private static StyleBoxFlat MakeBtnStyle(Color bg, Color border) => new()
    {
        BgColor = bg, BorderColor = border,
        BorderWidthLeft = 1, BorderWidthTop = 1, BorderWidthRight = 1, BorderWidthBottom = 1,
        CornerRadiusTopLeft = 2, CornerRadiusTopRight = 2, CornerRadiusBottomLeft = 2, CornerRadiusBottomRight = 2,
        ContentMarginLeft = 5, ContentMarginTop = 3, ContentMarginRight = 5, ContentMarginBottom = 3
    };

    private void BuildLayout()
    {
        _root = new Control { Name = "PilotUiRoot", AnchorRight = 1.0f, AnchorBottom = 1.0f, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_root);

        // Top Bar
        PanelContainer header = new() { AnchorRight = 1.0f, OffsetBottom = 50.0f };
        header.AddThemeStyleboxOverride("panel", _headerStyle);
        _root.AddChild(header);

        HBoxContainer hRow = new();
        hRow.AddThemeConstantOverride("separation", 14);
        header.AddChild(hRow);

        VBoxContainer titleCol = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        hRow.AddChild(titleCol);

        HBoxContainer tLine = new();
        tLine.AddThemeConstantOverride("separation", 10);
        _titleLabel = MakeLabel(14, new Color("#DFDED5"));
        _subtitleLabel = MakeLabel(12, new Color("#C49B4E"));
        tLine.AddChild(_titleLabel);
        tLine.AddChild(_subtitleLabel);
        titleCol.AddChild(tLine);

        _scenarioHeaderLabel = MakeLabel(11, new Color("#A6B0B5"));
        titleCol.AddChild(_scenarioHeaderLabel);

        _btnLang = MakeButton(() =>
        {
            _lang = _lang == UiLanguage.PtBr ? UiLanguage.En : UiLanguage.PtBr;
            ApplyLocalization();
        });
        hRow.AddChild(_btnLang);

        // Left Control Dock
        PanelContainer leftDock = new() { Position = new Vector2(12, 58), CustomMinimumSize = new Vector2(296, 0) };
        leftDock.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(leftDock);

        VBoxContainer leftCol = new();
        leftCol.AddThemeConstantOverride("separation", 5);
        leftDock.AddChild(leftCol);

        // Execution Mode Switcher (M2 Physics vs M1.1 Visual Demo)
        _secSimMode = MakeSectionHeader();
        leftCol.AddChild(_secSimMode);
        HBoxContainer modeSwitchRow = new();
        modeSwitchRow.AddThemeConstantOverride("separation", 4);
        _btnModePhysics = MakeButton(() => PhysicsModeToggled?.Invoke(true));
        _btnModeDemo = MakeButton(() => PhysicsModeToggled?.Invoke(false));
        _btnModePhysics.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnModeDemo.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        modeSwitchRow.AddChild(_btnModePhysics);
        modeSwitchRow.AddChild(_btnModeDemo);
        leftCol.AddChild(modeSwitchRow);
        leftCol.AddChild(new HSeparator());

        // ==================== M2 LIVE PHYSICS LEFT SECTION ====================
        _m2LeftSection = new VBoxContainer();
        _m2LeftSection.AddThemeConstantOverride("separation", 5);
        leftCol.AddChild(_m2LeftSection);

        _secM2Scen = MakeSectionHeader();
        _m2LeftSection.AddChild(_secM2Scen);

        _m2ScenarioDropdown = new OptionButton();
        _m2ScenarioDropdown.AddThemeFontSizeOverride("font_size", 11);
        for (int i = 0; i < AllM2ScenarioLabels.Length; i++)
        {
            _m2ScenarioDropdown.AddItem(AllM2ScenarioLabels[i], i);
        }
        _m2ScenarioDropdown.ItemSelected += idx =>
        {
            int i = (int)idx;
            if (i >= 0 && i < AllM2ScenarioIds.Length) HydraulicScenarioSelected?.Invoke(AllM2ScenarioIds[i]);
        };
        _m2LeftSection.AddChild(_m2ScenarioDropdown);

        _secTime = MakeSectionHeader();
        _m2LeftSection.AddChild(_secTime);

        HBoxContainer tRow1 = new();
        tRow1.AddThemeConstantOverride("separation", 3);
        _btnPlayPause = MakeButton(() => SimPausedToggled?.Invoke(!_simPaused));
        _btnStep1 = MakeButton(() => SimSingleStepRequested?.Invoke());
        _btnReset = MakeButton(() => SimResetRequested?.Invoke());
        foreach (Button b in new[] { _btnPlayPause, _btnStep1, _btnReset })
        {
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            tRow1.AddChild(b);
        }
        _m2LeftSection.AddChild(tRow1);

        HBoxContainer tRow2 = new();
        tRow2.AddThemeConstantOverride("separation", 3);
        double[] speeds = { 1.0, 2.0, 5.0, 10.0 };
        _speedBtns = new Button[speeds.Length];
        for (int i = 0; i < speeds.Length; i++)
        {
            double sp = speeds[i];
            Button sb = MakeButton(() => SimSpeedSelected?.Invoke(sp));
            sb.Text = $"{sp:F0}×";
            sb.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _speedBtns[i] = sb;
            tRow2.AddChild(sb);
        }
        _btnSave = MakeButton(() => SimSaveRequested?.Invoke());
        _btnLoad = MakeButton(() => SimLoadRequested?.Invoke());
        tRow2.AddChild(_btnSave);
        tRow2.AddChild(_btnLoad);
        _m2LeftSection.AddChild(tRow2);

        _secOverlays = MakeSectionHeader();
        _m2LeftSection.AddChild(_secOverlays);
        HBoxContainer ovRow = new();
        ovRow.AddThemeConstantOverride("separation", 3);
        HydraulicVisualOverlayMode[] ovModes =
        {
            HydraulicVisualOverlayMode.None,
            HydraulicVisualOverlayMode.Flow,
            HydraulicVisualOverlayMode.Pressure,
            HydraulicVisualOverlayMode.Level,
            HydraulicVisualOverlayMode.Energy
        };
        _overlayBtns = new Button[ovModes.Length];
        for (int i = 0; i < ovModes.Length; i++)
        {
            HydraulicVisualOverlayMode cap = ovModes[i];
            Button ob = MakeButton(() => DataOverlaySelected?.Invoke(cap));
            ob.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _overlayBtns[i] = ob;
            ovRow.AddChild(ob);
        }
        _m2LeftSection.AddChild(ovRow);

        _m2LeftSection.AddChild(new HSeparator());

        _secControls = MakeSectionHeader();
        _m2LeftSection.AddChild(_secControls);

        HBoxContainer pBtnRow = new();
        pBtnRow.AddThemeConstantOverride("separation", 4);
        _btnPumpToggle = MakeButton(() => TogglePrimaryPumpRequested?.Invoke());
        _btnPowerToggle = MakeButton(() => TogglePrimaryPumpPowerRequested?.Invoke());
        _btnPumpToggle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnPowerToggle.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        pBtnRow.AddChild(_btnPumpToggle);
        pBtnRow.AddChild(_btnPowerToggle);
        _m2LeftSection.AddChild(pBtnRow);

        _lblSpeed = MakeLabel(10, new Color("#C8D0D5"));
        _sldSpeed = new HSlider { MinValue = 25, MaxValue = 120, Step = 5, Value = 100 };
        _sldSpeed.ValueChanged += v => { UpdateSliderLabels(); PumpSpeedChanged?.Invoke(v / 100.0); };
        _m2LeftSection.AddChild(_lblSpeed);
        _m2LeftSection.AddChild(_sldSpeed);

        _lblValve = MakeLabel(10, new Color("#C8D0D5"));
        _sldValve = new HSlider { MinValue = 0, MaxValue = 100, Step = 5, Value = 100 };
        _sldValve.ValueChanged += v => { UpdateSliderLabels(); ValveOpeningChanged?.Invoke(v / 100.0); };
        _m2LeftSection.AddChild(_lblValve);
        _m2LeftSection.AddChild(_sldValve);

        _lblDemand = MakeLabel(10, new Color("#C8D0D5"));
        _sldDemand = new HSlider { MinValue = 0, MaxValue = 140, Step = 5, Value = 50 };
        _sldDemand.ValueChanged += v => { UpdateSliderLabels(); DemandFractionChanged?.Invoke(v); };
        _m2LeftSection.AddChild(_lblDemand);
        _m2LeftSection.AddChild(_sldDemand);

        _btnFaultToggle = MakeButton(() => ToggleFaultRequested?.Invoke());
        _m2LeftSection.AddChild(_btnFaultToggle);

        // ==================== M1.1 VISUAL DEMO LEFT SECTION ====================
        _demoLeftSection = new VBoxContainer { Visible = false };
        _demoLeftSection.AddThemeConstantOverride("separation", 5);
        leftCol.AddChild(_demoLeftSection);

        _secScenario = MakeSectionHeader();
        _demoLeftSection.AddChild(_secScenario);

        GridContainer scenGrid = new() { Columns = 3 };
        scenGrid.AddThemeConstantOverride("h_separation", 4);
        scenGrid.AddThemeConstantOverride("v_separation", 4);
        ScalabilityScenarioId[] scenIds =
        {
            ScalabilityScenarioId.PilotM1, ScalabilityScenarioId.S1, ScalabilityScenarioId.S2,
            ScalabilityScenarioId.S3, ScalabilityScenarioId.S4, ScalabilityScenarioId.S5
        };
        string[] scenLabels = { "M1 (10)", "S1 (25)", "S2 (100)", "S3 (500)", "S4 (1k)", "S5 (2.5k)" };
        _scenarioBtns = new Button[scenIds.Length];
        for (int i = 0; i < scenIds.Length; i++)
        {
            ScalabilityScenarioId captured = scenIds[i];
            Button b = MakeButton(() => ScenarioSelected?.Invoke(captured));
            b.Text = scenLabels[i];
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            _scenarioBtns[i] = b;
            scenGrid.AddChild(b);
        }
        _demoLeftSection.AddChild(scenGrid);

        _secRenderMode = MakeSectionHeader();
        _demoLeftSection.AddChild(_secRenderMode);
        ScalabilityRenderMode[] modes =
        {
            ScalabilityRenderMode.AirHybridInstanced,
            ScalabilityRenderMode.AirLodNodes,
            ScalabilityRenderMode.TechnicalIsolated,
            ScalabilityRenderMode.DioramaIsolated
        };
        _modeBtns = new Button[modes.Length];
        for (int i = 0; i < modes.Length; i++)
        {
            ScalabilityRenderMode captured = modes[i];
            Button b = MakeButton(() => RenderModeSelected?.Invoke(captured));
            _modeBtns[i] = b;
            _demoLeftSection.AddChild(b);
        }

        _btnStepCore = MakeButton(() => StepCoreRequested?.Invoke());
        _demoLeftSection.AddChild(_btnStepCore);

        // ==================== SHARED GRAPHICS & NAVIGATION ====================
        leftCol.AddChild(new HSeparator());
        _secGraphics = MakeSectionHeader();
        leftCol.AddChild(_secGraphics);

        HBoxContainer qRow = new();
        qRow.AddThemeConstantOverride("separation", 4);
        _btnLow = MakeButton(() => QualitySelected?.Invoke(GraphicsQualityPreset.Low));
        _btnMed = MakeButton(() => QualitySelected?.Invoke(GraphicsQualityPreset.Medium));
        _btnHigh = MakeButton(() => QualitySelected?.Invoke(GraphicsQualityPreset.High));
        foreach (Button b in new[] { _btnLow, _btnMed, _btnHigh })
        {
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            qRow.AddChild(b);
        }
        leftCol.AddChild(qRow);

        _secNav = MakeSectionHeader();
        leftCol.AddChild(_secNav);

        HBoxContainer camRow = new();
        camRow.AddThemeConstantOverride("separation", 4);
        _btnCamIso = MakeButton(() => CameraQuickViewRequested?.Invoke(0));
        _btnCamClose = MakeButton(() => CameraQuickViewRequested?.Invoke(1));
        _btnCamOver = MakeButton(() => CameraQuickViewRequested?.Invoke(2));
        foreach (Button b in new[] { _btnCamIso, _btnCamClose, _btnCamOver })
        {
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            camRow.AddChild(b);
        }
        leftCol.AddChild(camRow);

        HBoxContainer secRow = new();
        secRow.AddThemeConstantOverride("separation", 4);
        _btnSecPrev = MakeButton(() => SectorStepRequested?.Invoke(-1));
        _btnSecNext = MakeButton(() => SectorStepRequested?.Invoke(+1));
        _btnSecPrev.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnSecNext.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        secRow.AddChild(_btnSecPrev);
        secRow.AddChild(_btnSecNext);
        leftCol.AddChild(secRow);

        _sectorLabel = MakeLabel(10, new Color("#B7B5AB"), wrap: true);
        leftCol.AddChild(_sectorLabel);

        HBoxContainer chkRow = new();
        chkRow.AddThemeConstantOverride("separation", 4);
        _chkScale = MakeToggle(true, v => ScaleFigureToggled?.Invoke(v));
        _chkAnim = MakeToggle(true, v => DemoAnimToggled?.Invoke(v));
        _chkDiag = MakeToggle(false, v => SetDiagnosticsVisible(v));
        leftCol.AddChild(_chkScale);
        leftCol.AddChild(_chkAnim);
        leftCol.AddChild(_chkDiag);

        // ==================== RIGHT DOCK ====================
        PanelContainer rightDock = new()
        {
            AnchorLeft = 1.0f, AnchorRight = 1.0f,
            OffsetLeft = -332.0f, OffsetRight = -12.0f, OffsetTop = 58.0f
        };
        rightDock.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(rightDock);

        VBoxContainer rightCol = new();
        rightCol.AddThemeConstantOverride("separation", 5);
        rightDock.AddChild(rightCol);

        _secInspector = MakeSectionHeader();
        _inspectorBody = MakeLabel(11, new Color("#DFDED5"), wrap: true);
        rightCol.AddChild(_secInspector);
        rightCol.AddChild(_inspectorBody);
        rightCol.AddChild(new HSeparator());

        // M2 Live Solver & History Right Section
        _m2RightSection = new VBoxContainer();
        _m2RightSection.AddThemeConstantOverride("separation", 5);
        _secPhysics = MakeSectionHeader();
        _physicsBody = MakeLabel(11, new Color("#C8E0E8"), wrap: true);
        _secHistory = MakeSectionHeader();
        _historyBody = MakeLabel(10, new Color("#D4C49E"), wrap: true);
        _m2RightSection.AddChild(_secPhysics);
        _m2RightSection.AddChild(_physicsBody);
        _m2RightSection.AddChild(new HSeparator());
        _m2RightSection.AddChild(_secHistory);
        _m2RightSection.AddChild(_historyBody);
        _m2RightSection.AddChild(new HSeparator());
        rightCol.AddChild(_m2RightSection);

        // M1.1 Demo M0 Core Right Section
        _demoRightSection = new VBoxContainer { Visible = false };
        _demoRightSection.AddThemeConstantOverride("separation", 5);
        _secCore = MakeSectionHeader();
        _coreBody = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        _demoRightSection.AddChild(_secCore);
        _demoRightSection.AddChild(_coreBody);
        _demoRightSection.AddChild(new HSeparator());
        rightCol.AddChild(_demoRightSection);

        _secPerf = MakeSectionHeader();
        _perfBody = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        rightCol.AddChild(_secPerf);
        rightCol.AddChild(_perfBody);

        // Collapsible Diagnostics Drawer
        _diagPanel = new PanelContainer
        {
            AnchorLeft = 1.0f, AnchorRight = 1.0f, AnchorTop = 1.0f, AnchorBottom = 1.0f,
            OffsetLeft = -332.0f, OffsetRight = -12.0f, OffsetTop = -215.0f, OffsetBottom = -46.0f,
            Visible = false
        };
        _diagPanel.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(_diagPanel);

        VBoxContainer diagCol = new();
        diagCol.AddThemeConstantOverride("separation", 4);
        _diagPanel.AddChild(diagCol);

        _secDiag = MakeSectionHeader();
        _chkLodOverlay = MakeToggle(false, v => LodOverlayToggled?.Invoke(v));
        _chkStateStress = MakeToggle(false, v => StateStressToggled?.Invoke(v));
        _diagBody = MakeLabel(11, new Color("#DFDED5"), wrap: true);
        diagCol.AddChild(_secDiag);
        diagCol.AddChild(_chkLodOverlay);
        diagCol.AddChild(_chkStateStress);
        diagCol.AddChild(_diagBody);

        // Footer
        PanelContainer footer = new() { AnchorTop = 1.0f, AnchorRight = 1.0f, AnchorBottom = 1.0f, OffsetTop = -36.0f };
        footer.AddThemeStyleboxOverride("panel", _headerStyle);
        _root.AddChild(footer);

        HBoxContainer fRow = new();
        footer.AddChild(fRow);
        _hintLabel = MakeLabel(10, new Color("#B7B5AB"));
        _hintLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _noticeLabel = MakeLabel(10, new Color("#C49B4E"));
        fRow.AddChild(_hintLabel);
        fRow.AddChild(_noticeLabel);

        UpdateSliderLabels();
    }

    private void UpdateSliderLabels()
    {
        if (_lblSpeed is null) return;
        _lblSpeed.Text = $"{PilotLocalization.Tr(_lang, "ctrl.pump_speed")}: {_sldSpeed.Value:F0}%";
        _lblValve.Text = $"{PilotLocalization.Tr(_lang, "ctrl.valve_open")}: {_sldValve.Value:F0}%";
        _lblDemand.Text = $"{PilotLocalization.Tr(_lang, "ctrl.demand")}: {_sldDemand.Value:F0} m³/h";
    }

    private Label MakeSectionHeader() => MakeLabel(10, new Color("#8EA8B8"));

    private static Label MakeLabel(int fontSize, Color color, bool wrap = false)
    {
        Label l = new() { AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off };
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private Button MakeButton(Action onPressed)
    {
        Button b = new();
        b.AddThemeFontSizeOverride("font_size", 10);
        b.AddThemeColorOverride("font_color", new Color("#DFDED5"));
        b.AddThemeStyleboxOverride("normal", _btnNormal);
        b.AddThemeStyleboxOverride("hover", _btnHover);
        b.AddThemeStyleboxOverride("pressed", _btnActive);
        b.Pressed += onPressed;
        return b;
    }

    private static CheckButton MakeToggle(bool initial, Action<bool> onToggled)
    {
        CheckButton chk = new() { ButtonPressed = initial };
        chk.AddThemeFontSizeOverride("font_size", 10);
        chk.AddThemeColorOverride("font_color", new Color("#DFDED5"));
        chk.Toggled += pressed => onToggled(pressed);
        return chk;
    }

    private void ApplyLocalization()
    {
        if (_titleLabel is null) return;
        _titleLabel.Text = PilotLocalization.Tr(_lang, "app.title");
        _subtitleLabel.Text = PilotLocalization.Tr(_lang, _physicsMode ? "app.subtitle.m2" : "app.subtitle.demo");
        _noticeLabel.Text = PilotLocalization.Tr(_lang, _physicsMode ? "notice.m2" : "notice.pilot");
        _hintLabel.Text = PilotLocalization.Tr(_lang, "cam.controls_hint");
        _btnLang.Text = PilotLocalization.Tr(_lang, "btn.lang");

        _secSimMode.Text = PilotLocalization.Tr(_lang, "section.simmode");
        _btnModePhysics.Text = PilotLocalization.Tr(_lang, "simmode.physics");
        _btnModeDemo.Text = PilotLocalization.Tr(_lang, "simmode.demo");

        _secM2Scen.Text = PilotLocalization.Tr(_lang, "section.m2scenario");
        _secTime.Text = PilotLocalization.Tr(_lang, "section.time");
        _btnPlayPause.Text = PilotLocalization.Tr(_lang, _simPaused ? "time.play" : "time.pause");
        _btnStep1.Text = PilotLocalization.Tr(_lang, "time.step");
        _btnReset.Text = PilotLocalization.Tr(_lang, "time.reset");
        _btnSave.Text = PilotLocalization.Tr(_lang, "time.save");
        _btnLoad.Text = PilotLocalization.Tr(_lang, "time.load");

        _secOverlays.Text = PilotLocalization.Tr(_lang, "section.overlays");
        _overlayBtns[0].Text = PilotLocalization.Tr(_lang, "overlay.none");
        _overlayBtns[1].Text = PilotLocalization.Tr(_lang, "overlay.flow");
        _overlayBtns[2].Text = PilotLocalization.Tr(_lang, "overlay.pressure");
        _overlayBtns[3].Text = PilotLocalization.Tr(_lang, "overlay.level");
        _overlayBtns[4].Text = PilotLocalization.Tr(_lang, "overlay.energy");

        _secControls.Text = PilotLocalization.Tr(_lang, "section.controls");
        _btnPumpToggle.Text = PilotLocalization.Tr(_lang, "ctrl.pump_toggle");
        _btnPowerToggle.Text = PilotLocalization.Tr(_lang, "ctrl.pump_power");
        _btnFaultToggle.Text = PilotLocalization.Tr(_lang, "ctrl.fault");
        UpdateSliderLabels();

        _secScenario.Text = PilotLocalization.Tr(_lang, "section.scenario");
        _secRenderMode.Text = PilotLocalization.Tr(_lang, "section.rendermode");
        _modeBtns[0].Text = PilotLocalization.Tr(_lang, "mode.air_inst");
        _modeBtns[1].Text = PilotLocalization.Tr(_lang, "mode.air_nodes");
        _modeBtns[2].Text = PilotLocalization.Tr(_lang, "mode.tech");
        _modeBtns[3].Text = PilotLocalization.Tr(_lang, "mode.diorama");

        _secGraphics.Text = PilotLocalization.Tr(_lang, "section.graphics");
        _btnLow.Text = PilotLocalization.Tr(_lang, "quality.low");
        _btnMed.Text = PilotLocalization.Tr(_lang, "quality.medium");
        _btnHigh.Text = PilotLocalization.Tr(_lang, "quality.high");

        _secNav.Text = PilotLocalization.Tr(_lang, "section.navigation");
        _btnCamIso.Text = PilotLocalization.Tr(_lang, "cam.iso");
        _btnCamClose.Text = PilotLocalization.Tr(_lang, "cam.closeup");
        _btnCamOver.Text = PilotLocalization.Tr(_lang, "cam.overview");
        _btnSecPrev.Text = PilotLocalization.Tr(_lang, "sector.prev");
        _btnSecNext.Text = PilotLocalization.Tr(_lang, "sector.next");
        _sectorLabel.Text = _activeSectorLabel;

        _chkScale.Text = PilotLocalization.Tr(_lang, "toggle.scale_figure");
        _chkAnim.Text = PilotLocalization.Tr(_lang, "toggle.anim");
        _chkDiag.Text = PilotLocalization.Tr(_lang, "toggle.diag");
        _chkLodOverlay.Text = PilotLocalization.Tr(_lang, "toggle.lod_overlay");
        _chkStateStress.Text = PilotLocalization.Tr(_lang, "toggle.state_stress");
        _btnStepCore.Text = PilotLocalization.Tr(_lang, "btn.step_core");

        _secInspector.Text = PilotLocalization.Tr(_lang, "section.inspector");
        _secPhysics.Text = PilotLocalization.Tr(_lang, "section.physics");
        _secHistory.Text = PilotLocalization.Tr(_lang, "section.history");
        _secCore.Text = PilotLocalization.Tr(_lang, "section.core");
        _secPerf.Text = PilotLocalization.Tr(_lang, "section.perf");
        _secDiag.Text = PilotLocalization.Tr(_lang, "section.diag");

        RefreshInspectorBody();
    }

    private void RefreshInspectorBody()
    {
        if (_inspectorBody is null) return;
        if (_selectedEquipment is null)
        {
            _inspectorBody.Text = PilotLocalization.Tr(_lang, "inspector.none");
        }
        else
        {
            _inspectorBody.Text =
                $"{_selectedEquipment.DisplayName}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.id")}: {_selectedEquipment.Id.Value}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.sector")}: {_selectedEquipment.SectorId} / {_selectedEquipment.ProcessUnitId}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.state")}: {_selectedEquipment.OperationalState}" +
                (_physicsMode ? _lastInspectorPhysicsBlock : $" ({_selectedEquipment.DemonstrativeLoadFactor * 100:F0}%)");
        }
    }

    private void UpdateHighlights()
    {
        if (_scenarioBtns.Length == 0) return;

        SetActive(_btnModePhysics, _physicsMode);
        SetActive(_btnModeDemo, !_physicsMode);

        double[] speeds = { 1.0, 2.0, 5.0, 10.0 };
        for (int i = 0; i < speeds.Length; i++) SetActive(_speedBtns[i], Math.Abs(speeds[i] - _simSpeed) < 0.01);

        for (int i = 0; i < _overlayBtns.Length; i++) SetActive(_overlayBtns[i], (int)_activeOverlay == i);

        ScalabilityScenarioId[] ids =
        {
            ScalabilityScenarioId.PilotM1, ScalabilityScenarioId.S1, ScalabilityScenarioId.S2,
            ScalabilityScenarioId.S3, ScalabilityScenarioId.S4, ScalabilityScenarioId.S5
        };
        for (int i = 0; i < ids.Length; i++) SetActive(_scenarioBtns[i], ids[i] == _activeScenario);

        ScalabilityRenderMode[] modes =
        {
            ScalabilityRenderMode.AirHybridInstanced, ScalabilityRenderMode.AirLodNodes,
            ScalabilityRenderMode.TechnicalIsolated, ScalabilityRenderMode.DioramaIsolated
        };
        for (int i = 0; i < modes.Length; i++) SetActive(_modeBtns[i], modes[i] == _activeMode);

        SetActive(_btnLow, _activeQuality == GraphicsQualityPreset.Low);
        SetActive(_btnMed, _activeQuality == GraphicsQualityPreset.Medium);
        SetActive(_btnHigh, _activeQuality == GraphicsQualityPreset.High);
    }

    private void SetActive(Button b, bool active) => b.AddThemeStyleboxOverride("normal", active ? _btnActive : _btnNormal);
}
