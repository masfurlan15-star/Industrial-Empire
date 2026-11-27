using System;
using System.Globalization;
using Godot;
using IndustrialEmpire.Application;
using IndustrialEmpire.Core;

namespace IndustrialEmpire.Game;

/// <summary>
/// Clean, restrained industrial 2D UI for M1.1 Adaptive Industrial Realism:
/// scenario selector (Pilot, S1..S5), render mode comparator, sector navigation,
/// optional diagnostics drawer (LOD distribution + overlay + simultaneous state updates), PT-BR / EN.
/// </summary>
public partial class PilotUiController : CanvasLayer
{
    public event Action<ScalabilityScenarioId>? ScenarioSelected;
    public event Action<ScalabilityRenderMode>? RenderModeSelected;
    public event Action<GraphicsQualityPreset>? QualitySelected;
    public event Action<int>? CameraQuickViewRequested; // 0=Iso, 1=Closeup, 2=Overview
    public event Action<int>? SectorStepRequested;      // -1 or +1
    public event Action<bool>? ScaleFigureToggled;
    public event Action<bool>? DemoAnimToggled;
    public event Action<bool>? LodOverlayToggled;
    public event Action<bool>? StateStressToggled;
    public event Action? StepCoreRequested;

    private UiLanguage _lang = UiLanguage.PtBr;
    private ScalabilityScenarioId _activeScenario = ScalabilityScenarioId.S1;
    private ScalabilityRenderMode _activeMode = ScalabilityRenderMode.AirHybridInstanced;
    private GraphicsQualityPreset _activeQuality = GraphicsQualityPreset.Medium;
    private EquipmentEntity? _selectedEquipment;
    private string _activeSectorLabel = "SEC-01";
    private bool _diagVisible;

    private Control _root = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private Label _scenarioHeaderLabel = null!;
    private Label _noticeLabel = null!;
    private Label _hintLabel = null!;

    private Label _secScenario = null!;
    private Label _secRenderMode = null!;
    private Label _secGraphics = null!;
    private Label _secNav = null!;
    private Label _sectorLabel = null!;
    private Label _secInspector = null!;
    private Label _inspectorBody = null!;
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

    public void SetLanguage(UiLanguage lang)
    {
        _lang = lang;
        ApplyLocalization();
    }

    public void SetDiagnosticsVisible(bool visible)
    {
        _diagVisible = visible;
        if (_diagPanel is not null) _diagPanel.Visible = visible;
        if (_chkDiag is not null && _chkDiag.ButtonPressed != visible) _chkDiag.SetPressedNoSignal(visible);
    }

    public void SyncState(
        ScalabilityScenarioId scenario,
        ScalabilityRenderMode mode,
        GraphicsQualityPreset quality,
        EquipmentEntity? selected,
        string scenarioTitle,
        string sectorTitle,
        bool lodOverlay,
        bool stateStress)
    {
        _activeScenario = scenario;
        _activeMode = mode;
        _activeQuality = quality;
        _selectedEquipment = selected;
        _activeSectorLabel = sectorTitle;
        if (_scenarioHeaderLabel is not null) _scenarioHeaderLabel.Text = scenarioTitle;
        if (_chkLodOverlay is not null) _chkLodOverlay.SetPressedNoSignal(lodOverlay);
        if (_chkStateStress is not null) _chkStateStress.SetPressedNoSignal(stateStress);
        ApplyLocalization();
        UpdateHighlights();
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
            $"Draw Calls: {drawCalls} | Tris: {primitives:N0}\n" +
            $"Equip: {stats.EquipmentCount:N0} | Props: {stats.InfrastructurePropCount:N0}\n" +
            $"RAM: {staticRamMb.ToString("F1", CultureInfo.InvariantCulture)} MB | VRAM: {vramMb.ToString("F0", CultureInfo.InvariantCulture)} MB\n" +
            $"Renderer: {rendererName} | {viewportSize.X}×{viewportSize.Y}";

        if (_diagBody is not null)
        {
            _diagBody.Text =
                $"LOD0 (Tech): {stats.Lod0Count}  |  LOD1 (Dior): {stats.Lod1Count}\n" +
                $"LOD2 (Simp): {stats.Lod2Count}  |  LOD3 (Aggr): {stats.Lod3Count}\n" +
                $"LOD0 Nodes: {stats.ActiveLod0Nodes} | MultiMesh Batches: {stats.ActiveMultiMeshBatches}\n" +
                $"LOD Eval: {stats.LodEvalMs.ToString("F2", CultureInfo.InvariantCulture)} ms (Δ {stats.LodTransitionsLastPass})\n" +
                $"State Driver: {stats.StateDriverMs.ToString("F2", CultureInfo.InvariantCulture)} ms | Visual Sync: {stats.VisualSyncMs.ToString("F2", CultureInfo.InvariantCulture)} ms";
        }
    }

    private void BuildStyles()
    {
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.15f, 0.18f, 0.20f, 0.90f),
            BorderColor = new Color(0.35f, 0.41f, 0.45f, 0.85f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginLeft = 10,
            ContentMarginTop = 8,
            ContentMarginRight = 10,
            ContentMarginBottom = 8
        };

        _headerStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.13f, 0.16f, 0.18f, 0.94f),
            BorderColor = new Color(0.28f, 0.39f, 0.46f, 0.95f),
            BorderWidthBottom = 2,
            ContentMarginLeft = 14,
            ContentMarginTop = 7,
            ContentMarginRight = 14,
            ContentMarginBottom = 7
        };

        _btnNormal = MakeBtnStyle(new Color("#272E33"), new Color("#48535B"));
        _btnHover = MakeBtnStyle(new Color("#323C43"), new Color("#6B7B86"));
        _btnActive = MakeBtnStyle(new Color("#345B70"), new Color("#C49B4E"));
    }

    private static StyleBoxFlat MakeBtnStyle(Color bg, Color border) => new()
    {
        BgColor = bg,
        BorderColor = border,
        BorderWidthLeft = 1,
        BorderWidthTop = 1,
        BorderWidthRight = 1,
        BorderWidthBottom = 1,
        CornerRadiusTopLeft = 2,
        CornerRadiusTopRight = 2,
        CornerRadiusBottomLeft = 2,
        CornerRadiusBottomRight = 2,
        ContentMarginLeft = 6,
        ContentMarginTop = 4,
        ContentMarginRight = 6,
        ContentMarginBottom = 4
    };

    private void BuildLayout()
    {
        _root = new Control { Name = "PilotUiRoot", AnchorRight = 1.0f, AnchorBottom = 1.0f, MouseFilter = Control.MouseFilterEnum.Ignore };
        AddChild(_root);

        // Top Bar
        PanelContainer header = new() { AnchorRight = 1.0f, OffsetBottom = 52.0f };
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
        PanelContainer leftDock = new() { Position = new Vector2(12, 62), CustomMinimumSize = new Vector2(292, 0) };
        leftDock.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(leftDock);

        VBoxContainer leftCol = new();
        leftCol.AddThemeConstantOverride("separation", 6);
        leftDock.AddChild(leftCol);

        _secScenario = MakeSectionHeader();
        leftCol.AddChild(_secScenario);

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
        leftCol.AddChild(scenGrid);

        leftCol.AddChild(new HSeparator());

        _secRenderMode = MakeSectionHeader();
        leftCol.AddChild(_secRenderMode);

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
            leftCol.AddChild(b);
        }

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

        leftCol.AddChild(new HSeparator());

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

        _sectorLabel = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        leftCol.AddChild(_sectorLabel);

        _chkScale = MakeToggle(true, v => ScaleFigureToggled?.Invoke(v));
        _chkAnim = MakeToggle(true, v => DemoAnimToggled?.Invoke(v));
        _chkDiag = MakeToggle(false, v => SetDiagnosticsVisible(v));
        leftCol.AddChild(_chkScale);
        leftCol.AddChild(_chkAnim);
        leftCol.AddChild(_chkDiag);

        _btnStepCore = MakeButton(() => StepCoreRequested?.Invoke());
        leftCol.AddChild(_btnStepCore);

        // Right Dock (Inspector + Core + Performance)
        PanelContainer rightDock = new()
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -318.0f,
            OffsetRight = -12.0f,
            OffsetTop = 62.0f
        };
        rightDock.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(rightDock);

        VBoxContainer rightCol = new();
        rightCol.AddThemeConstantOverride("separation", 6);
        rightDock.AddChild(rightCol);

        _secInspector = MakeSectionHeader();
        _inspectorBody = MakeLabel(11, new Color("#DFDED5"), wrap: true);
        rightCol.AddChild(_secInspector);
        rightCol.AddChild(_inspectorBody);
        rightCol.AddChild(new HSeparator());

        _secCore = MakeSectionHeader();
        _coreBody = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        rightCol.AddChild(_secCore);
        rightCol.AddChild(_coreBody);
        rightCol.AddChild(new HSeparator());

        _secPerf = MakeSectionHeader();
        _perfBody = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        rightCol.AddChild(_secPerf);
        rightCol.AddChild(_perfBody);

        // Optional Diagnostics Drawer (bottom-right above footer — off by default so standard HUD stays clean!)
        _diagPanel = new PanelContainer
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            AnchorTop = 1.0f,
            AnchorBottom = 1.0f,
            OffsetLeft = -318.0f,
            OffsetRight = -12.0f,
            OffsetTop = -238.0f,
            OffsetBottom = -52.0f,
            Visible = false
        };
        _diagPanel.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(_diagPanel);

        VBoxContainer diagCol = new();
        diagCol.AddThemeConstantOverride("separation", 5);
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
        PanelContainer footer = new() { AnchorTop = 1.0f, AnchorRight = 1.0f, AnchorBottom = 1.0f, OffsetTop = -40.0f };
        footer.AddThemeStyleboxOverride("panel", _headerStyle);
        _root.AddChild(footer);

        HBoxContainer fRow = new();
        footer.AddChild(fRow);
        _hintLabel = MakeLabel(11, new Color("#B7B5AB"));
        _hintLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _noticeLabel = MakeLabel(11, new Color("#C49B4E"));
        fRow.AddChild(_hintLabel);
        fRow.AddChild(_noticeLabel);
    }

    private Label MakeSectionHeader() => MakeLabel(11, new Color("#8EA8B8"));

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
        b.AddThemeFontSizeOverride("font_size", 11);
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
        chk.AddThemeFontSizeOverride("font_size", 11);
        chk.AddThemeColorOverride("font_color", new Color("#DFDED5"));
        chk.Toggled += pressed => onToggled(pressed);
        return chk;
    }

    private void ApplyLocalization()
    {
        if (_titleLabel is null) return;
        _titleLabel.Text = PilotLocalization.Tr(_lang, "app.title");
        _subtitleLabel.Text = PilotLocalization.Tr(_lang, "app.subtitle");
        _noticeLabel.Text = PilotLocalization.Tr(_lang, "notice.pilot");
        _hintLabel.Text = PilotLocalization.Tr(_lang, "cam.controls_hint");
        _btnLang.Text = PilotLocalization.Tr(_lang, "btn.lang");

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
        _secCore.Text = PilotLocalization.Tr(_lang, "section.core");
        _secPerf.Text = PilotLocalization.Tr(_lang, "section.perf");
        _secDiag.Text = PilotLocalization.Tr(_lang, "section.diag");

        if (_selectedEquipment is null)
        {
            _inspectorBody.Text = PilotLocalization.Tr(_lang, "inspector.none");
        }
        else
        {
            _inspectorBody.Text =
                $"{_selectedEquipment.DisplayName}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.id")}: {_selectedEquipment.Id.Value}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.catalog")}: {_selectedEquipment.Catalog.CatalogId.Value}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.sector")}: {_selectedEquipment.SectorId} / {_selectedEquipment.ProcessUnitId}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.state")}: {_selectedEquipment.OperationalState} ({(_selectedEquipment.DemonstrativeLoadFactor * 100):F0}% • rev {_selectedEquipment.StateRevision})\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.dims")}: {_selectedEquipment.Catalog.DimensionsLabel}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.ports")}: {_selectedEquipment.Catalog.Ports.Count}";
        }
    }

    private void UpdateHighlights()
    {
        if (_scenarioBtns.Length == 0) return;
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
