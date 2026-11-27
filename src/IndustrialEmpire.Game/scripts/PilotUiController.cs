using System;
using System.Globalization;
using Godot;
using IndustrialEmpire.Application;

namespace IndustrialEmpire.Game;

/// <summary>
/// Clean, restrained industrial 2D UI adhering to ART_BIBLE.md:
/// graphite/steel/blue hierarchy, zero neon/glow/gradients, full PT-BR / EN localization.
/// </summary>
public partial class PilotUiController : CanvasLayer
{
    public event Action<VisualProposal>? ProposalSelected;
    public event Action<GraphicsQualityPreset>? QualitySelected;
    public event Action<CameraPreset>? CameraPresetSelected;
    public event Action<bool>? ScaleFigureToggled;
    public event Action<bool>? DemoAnimToggled;
    public event Action? StepCoreRequested;

    private UiLanguage _lang = UiLanguage.PtBr;
    private VisualProposal _activeProposal = VisualProposal.TechnicalRealism;
    private GraphicsQualityPreset _activeQuality = GraphicsQualityPreset.Medium;
    private EquipmentInfo? _selectedEquipment;

    private Control _root = null!;
    private Label _titleLabel = null!;
    private Label _subtitleLabel = null!;
    private Label _stationLabel = null!;
    private Label _noticeLabel = null!;
    private Label _proposalSectionLabel = null!;
    private Label _proposalDescLabel = null!;
    private Label _graphicsSectionLabel = null!;
    private Label _cameraSectionLabel = null!;
    private Label _hintLabel = null!;
    private Label _inspectorSectionLabel = null!;
    private Label _inspectorBodyLabel = null!;
    private Label _coreSectionLabel = null!;
    private Label _coreBodyLabel = null!;
    private Label _perfSectionLabel = null!;
    private Label _perfBodyLabel = null!;

    private Button _btnPropA = null!;
    private Button _btnPropB = null!;
    private Button _btnLow = null!;
    private Button _btnMed = null!;
    private Button _btnHigh = null!;
    private Button _btnCamIso = null!;
    private Button _btnCamPump = null!;
    private Button _btnCamPanel = null!;
    private Button _btnCamOver = null!;
    private CheckButton _chkScale = null!;
    private CheckButton _chkAnim = null!;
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
        UpdateButtonHighlightStates();
    }

    public void SetUiVisible(bool visible)
    {
        if (_root is not null)
        {
            _root.Visible = visible;
        }
    }

    public void SetLanguage(UiLanguage language)
    {
        _lang = language;
        ApplyLocalization();
    }

    public void SyncState(VisualProposal proposal, GraphicsQualityPreset quality, EquipmentInfo? selected)
    {
        _activeProposal = proposal;
        _activeQuality = quality;
        _selectedEquipment = selected;
        ApplyLocalization();
        UpdateButtonHighlightStates();
    }

    public void UpdateCoreSummary(SimulationSummaryDto summary)
    {
        if (_coreBodyLabel is null) return;
        _coreBodyLabel.Text =
            $"Seed: {summary.RootSeed} | Tick: {summary.Tick}\n" +
            $"Invariants: {(summary.InvariantsValid ? "OK" : "FAIL")} | Events: {summary.EventCount}\n" +
            $"Digest: {summary.CanonicalDigest[..16]}…";
    }

    public void UpdatePerformanceTelemetry(
        double fps,
        double frameTimeMs,
        int drawCalls,
        int primitives,
        double staticRamMb,
        string rendererName,
        Vector2I viewportSize,
        int materialsCount)
    {
        if (_perfBodyLabel is null) return;
        _perfBodyLabel.Text =
            $"{PilotLocalization.Tr(_lang, "perf.fps")}: {fps.ToString("F1", CultureInfo.InvariantCulture)}  " +
            $"({frameTimeMs.ToString("F2", CultureInfo.InvariantCulture)} ms)\n" +
            $"{PilotLocalization.Tr(_lang, "perf.drawcalls")}: {drawCalls} | " +
            $"{PilotLocalization.Tr(_lang, "perf.primitives")}: {primitives:N0}\n" +
            $"{PilotLocalization.Tr(_lang, "perf.ram")}: {staticRamMb.ToString("F1", CultureInfo.InvariantCulture)} MB | Mat: {materialsCount}\n" +
            $"{PilotLocalization.Tr(_lang, "perf.renderer")}: {rendererName}\n" +
            $"{PilotLocalization.Tr(_lang, "perf.resolution")}: {viewportSize.X}×{viewportSize.Y}";
    }

    private void BuildStyles()
    {
        _panelStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.16f, 0.19f, 0.21f, 0.90f),
            BorderColor = new Color(0.36f, 0.42f, 0.46f, 0.85f),
            BorderWidthLeft = 1,
            BorderWidthTop = 1,
            BorderWidthRight = 1,
            BorderWidthBottom = 1,
            CornerRadiusTopLeft = 3,
            CornerRadiusTopRight = 3,
            CornerRadiusBottomLeft = 3,
            CornerRadiusBottomRight = 3,
            ContentMarginLeft = 12,
            ContentMarginTop = 10,
            ContentMarginRight = 12,
            ContentMarginBottom = 10
        };

        _headerStyle = new StyleBoxFlat
        {
            BgColor = new Color(0.14f, 0.17f, 0.19f, 0.94f),
            BorderColor = new Color(0.28f, 0.39f, 0.46f, 0.95f),
            BorderWidthBottom = 2,
            ContentMarginLeft = 14,
            ContentMarginTop = 8,
            ContentMarginRight = 14,
            ContentMarginBottom = 8
        };

        _btnNormal = MakeBtnStyle(new Color("#293035"), new Color("#4B555C"));
        _btnHover = MakeBtnStyle(new Color("#333D44"), new Color("#6B7B86"));
        _btnActive = MakeBtnStyle(new Color("#345B70"), new Color("#BD9853"));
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
        ContentMarginLeft = 8,
        ContentMarginTop = 5,
        ContentMarginRight = 8,
        ContentMarginBottom = 5
    };

    private void BuildLayout()
    {
        _root = new Control
        {
            Name = "PilotUiRoot",
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            MouseFilter = Control.MouseFilterEnum.Ignore
        };
        AddChild(_root);

        // Top Header Bar
        PanelContainer header = new()
        {
            AnchorRight = 1.0f,
            OffsetBottom = 56.0f
        };
        header.AddThemeStyleboxOverride("panel", _headerStyle);
        _root.AddChild(header);

        HBoxContainer headerRow = new();
        headerRow.AddThemeConstantOverride("separation", 16);
        header.AddChild(headerRow);

        VBoxContainer titleBox = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        headerRow.AddChild(titleBox);

        HBoxContainer titleLine = new();
        titleLine.AddThemeConstantOverride("separation", 12);
        titleBox.AddChild(titleLine);

        _titleLabel = MakeLabel(15, new Color("#DFDED5"));
        _subtitleLabel = MakeLabel(12, new Color("#BD9853"));
        titleLine.AddChild(_titleLabel);
        titleLine.AddChild(_subtitleLabel);

        _stationLabel = MakeLabel(12, new Color("#A6B0B5"));
        titleBox.AddChild(_stationLabel);

        _btnLang = MakeButton(() =>
        {
            _lang = _lang == UiLanguage.PtBr ? UiLanguage.En : UiLanguage.PtBr;
            ApplyLocalization();
        });
        headerRow.AddChild(_btnLang);

        // Left Control Dock
        PanelContainer leftDock = new()
        {
            Position = new Vector2(12, 68),
            CustomMinimumSize = new Vector2(288, 0)
        };
        leftDock.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(leftDock);

        VBoxContainer leftCol = new();
        leftCol.AddThemeConstantOverride("separation", 8);
        leftDock.AddChild(leftCol);

        _proposalSectionLabel = MakeSectionHeader();
        leftCol.AddChild(_proposalSectionLabel);

        _btnPropA = MakeButton(() => ProposalSelected?.Invoke(VisualProposal.TechnicalRealism));
        _btnPropB = MakeButton(() => ProposalSelected?.Invoke(VisualProposal.StylizedDiorama));
        leftCol.AddChild(_btnPropA);
        leftCol.AddChild(_btnPropB);

        _proposalDescLabel = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        leftCol.AddChild(_proposalDescLabel);

        leftCol.AddChild(new HSeparator());

        _graphicsSectionLabel = MakeSectionHeader();
        leftCol.AddChild(_graphicsSectionLabel);

        HBoxContainer qualRow = new();
        qualRow.AddThemeConstantOverride("separation", 6);
        _btnLow = MakeButton(() => QualitySelected?.Invoke(GraphicsQualityPreset.Low));
        _btnMed = MakeButton(() => QualitySelected?.Invoke(GraphicsQualityPreset.Medium));
        _btnHigh = MakeButton(() => QualitySelected?.Invoke(GraphicsQualityPreset.High));
        _btnLow.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnMed.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnHigh.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        qualRow.AddChild(_btnLow);
        qualRow.AddChild(_btnMed);
        qualRow.AddChild(_btnHigh);
        leftCol.AddChild(qualRow);

        leftCol.AddChild(new HSeparator());

        _cameraSectionLabel = MakeSectionHeader();
        leftCol.AddChild(_cameraSectionLabel);

        GridContainer camGrid = new() { Columns = 2 };
        camGrid.AddThemeConstantOverride("h_separation", 6);
        camGrid.AddThemeConstantOverride("v_separation", 6);
        _btnCamIso = MakeButton(() => CameraPresetSelected?.Invoke(CameraPreset.Isometric));
        _btnCamPump = MakeButton(() => CameraPresetSelected?.Invoke(CameraPreset.PumpCloseup));
        _btnCamPanel = MakeButton(() => CameraPresetSelected?.Invoke(CameraPreset.PanelAndGauges));
        _btnCamOver = MakeButton(() => CameraPresetSelected?.Invoke(CameraPreset.Overview));
        foreach (Button b in new[] { _btnCamIso, _btnCamPump, _btnCamPanel, _btnCamOver })
        {
            b.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            camGrid.AddChild(b);
        }
        leftCol.AddChild(camGrid);

        _chkScale = new CheckButton { ButtonPressed = true };
        _chkScale.AddThemeFontSizeOverride("font_size", 12);
        _chkScale.AddThemeColorOverride("font_color", new Color("#DFDED5"));
        _chkScale.Toggled += pressed => ScaleFigureToggled?.Invoke(pressed);
        leftCol.AddChild(_chkScale);

        _chkAnim = new CheckButton { ButtonPressed = true };
        _chkAnim.AddThemeFontSizeOverride("font_size", 12);
        _chkAnim.AddThemeColorOverride("font_color", new Color("#DFDED5"));
        _chkAnim.Toggled += pressed => DemoAnimToggled?.Invoke(pressed);
        leftCol.AddChild(_chkAnim);

        _btnStepCore = MakeButton(() => StepCoreRequested?.Invoke());
        leftCol.AddChild(_btnStepCore);

        // Right Telemetry & Inspector Dock
        PanelContainer rightDock = new()
        {
            AnchorLeft = 1.0f,
            AnchorRight = 1.0f,
            OffsetLeft = -318.0f,
            OffsetRight = -12.0f,
            OffsetTop = 68.0f
        };
        rightDock.AddThemeStyleboxOverride("panel", _panelStyle);
        _root.AddChild(rightDock);

        VBoxContainer rightCol = new();
        rightCol.AddThemeConstantOverride("separation", 8);
        rightDock.AddChild(rightCol);

        _inspectorSectionLabel = MakeSectionHeader();
        _inspectorBodyLabel = MakeLabel(12, new Color("#DFDED5"), wrap: true);
        rightCol.AddChild(_inspectorSectionLabel);
        rightCol.AddChild(_inspectorBodyLabel);

        rightCol.AddChild(new HSeparator());

        _coreSectionLabel = MakeSectionHeader();
        _coreBodyLabel = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        rightCol.AddChild(_coreSectionLabel);
        rightCol.AddChild(_coreBodyLabel);

        rightCol.AddChild(new HSeparator());

        _perfSectionLabel = MakeSectionHeader();
        _perfBodyLabel = MakeLabel(11, new Color("#B7B5AB"), wrap: true);
        rightCol.AddChild(_perfSectionLabel);
        rightCol.AddChild(_perfBodyLabel);

        // Bottom Controls & Pilot Notice Bar
        PanelContainer footer = new()
        {
            AnchorTop = 1.0f,
            AnchorRight = 1.0f,
            AnchorBottom = 1.0f,
            OffsetTop = -44.0f
        };
        footer.AddThemeStyleboxOverride("panel", _headerStyle);
        _root.AddChild(footer);

        HBoxContainer footerRow = new();
        footer.AddChild(footerRow);
        _hintLabel = MakeLabel(11, new Color("#B7B5AB"));
        _hintLabel.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _noticeLabel = MakeLabel(11, new Color("#BD9853"));
        footerRow.AddChild(_hintLabel);
        footerRow.AddChild(_noticeLabel);
    }

    private Label MakeSectionHeader() => MakeLabel(11, new Color("#8EA8B8"));

    private static Label MakeLabel(int fontSize, Color color, bool wrap = false)
    {
        Label l = new()
        {
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off
        };
        l.AddThemeFontSizeOverride("font_size", fontSize);
        l.AddThemeColorOverride("font_color", color);
        return l;
    }

    private Button MakeButton(Action onPressed)
    {
        Button b = new();
        b.AddThemeFontSizeOverride("font_size", 12);
        b.AddThemeColorOverride("font_color", new Color("#DFDED5"));
        b.AddThemeStyleboxOverride("normal", _btnNormal);
        b.AddThemeStyleboxOverride("hover", _btnHover);
        b.AddThemeStyleboxOverride("pressed", _btnActive);
        b.Pressed += onPressed;
        return b;
    }

    private void ApplyLocalization()
    {
        if (_titleLabel is null) return;

        _titleLabel.Text = PilotLocalization.Tr(_lang, "app.title");
        _subtitleLabel.Text = PilotLocalization.Tr(_lang, "app.subtitle");
        _stationLabel.Text = PilotLocalization.Tr(_lang, "station.id");
        _noticeLabel.Text = PilotLocalization.Tr(_lang, "notice.pilot");
        _btnLang.Text = PilotLocalization.Tr(_lang, "btn.lang");

        _proposalSectionLabel.Text = PilotLocalization.Tr(_lang, "section.proposal");
        _btnPropA.Text = PilotLocalization.Tr(_lang, "proposal.a");
        _btnPropB.Text = PilotLocalization.Tr(_lang, "proposal.b");
        _proposalDescLabel.Text = PilotLocalization.Tr(
            _lang,
            _activeProposal == VisualProposal.TechnicalRealism ? "proposal.a.desc" : "proposal.b.desc");

        _graphicsSectionLabel.Text = PilotLocalization.Tr(_lang, "section.graphics");
        _btnLow.Text = PilotLocalization.Tr(_lang, "quality.low");
        _btnMed.Text = PilotLocalization.Tr(_lang, "quality.medium");
        _btnHigh.Text = PilotLocalization.Tr(_lang, "quality.high");

        _cameraSectionLabel.Text = PilotLocalization.Tr(_lang, "section.camera");
        _btnCamIso.Text = PilotLocalization.Tr(_lang, "cam.iso");
        _btnCamPump.Text = PilotLocalization.Tr(_lang, "cam.pump");
        _btnCamPanel.Text = PilotLocalization.Tr(_lang, "cam.panel");
        _btnCamOver.Text = PilotLocalization.Tr(_lang, "cam.overview");
        _chkScale.Text = PilotLocalization.Tr(_lang, "toggle.scale_figure");
        _chkAnim.Text = PilotLocalization.Tr(_lang, "toggle.anim");
        _btnStepCore.Text = PilotLocalization.Tr(_lang, "btn.step_core");
        _hintLabel.Text = PilotLocalization.Tr(_lang, "cam.controls_hint");

        _inspectorSectionLabel.Text = PilotLocalization.Tr(_lang, "section.inspector");
        _coreSectionLabel.Text = PilotLocalization.Tr(_lang, "section.core");
        _perfSectionLabel.Text = PilotLocalization.Tr(_lang, "section.perf");

        if (_selectedEquipment is null)
        {
            _inspectorBodyLabel.Text = PilotLocalization.Tr(_lang, "inspector.none");
        }
        else
        {
            _inspectorBodyLabel.Text =
                $"{PilotLocalization.Tr(_lang, _selectedEquipment.NameKey)}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.id")}: {_selectedEquipment.StableId}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.family")}: {_selectedEquipment.Family}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.status")}: {PilotLocalization.Tr(_lang, _selectedEquipment.StatusKey)}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.dims")}: {_selectedEquipment.Dimensions}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.core_link")}: {_selectedEquipment.CoreAssetId}\n" +
                $"{PilotLocalization.Tr(_lang, "inspector.specs")}: {PilotLocalization.Tr(_lang, _selectedEquipment.SpecKey)}";
        }
    }

    private void UpdateButtonHighlightStates()
    {
        if (_btnPropA is null) return;
        SetBtnActive(_btnPropA, _activeProposal == VisualProposal.TechnicalRealism);
        SetBtnActive(_btnPropB, _activeProposal == VisualProposal.StylizedDiorama);
        SetBtnActive(_btnLow, _activeQuality == GraphicsQualityPreset.Low);
        SetBtnActive(_btnMed, _activeQuality == GraphicsQualityPreset.Medium);
        SetBtnActive(_btnHigh, _activeQuality == GraphicsQualityPreset.High);
    }

    private void SetBtnActive(Button btn, bool active)
    {
        btn.AddThemeStyleboxOverride("normal", active ? _btnActive : _btnNormal);
    }
}
