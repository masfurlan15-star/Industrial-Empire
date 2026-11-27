using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using IndustrialEmpire.Application.Automation;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;
using AutoSignalQuality = IndustrialEmpire.Core.Automation.SignalQuality;

namespace IndustrialEmpire.Game;

/// <summary>
/// M4 Automation & Control Workspace Overlay Panel (v0.5.0).
/// Houses three integrated industrial views following AIR Art Bible & ISA-101 High-Performance HMI guidelines:
///   Tab 0 — Visual FBD Editor & Online Monitoring
///   Tab 1 — High-Performance HMI (Supervisório), Alarms, Trends & Virtual Commissioning
///   Tab 2 — Open-Ended M4 Automation Challenges (A01–A07)
/// </summary>
public partial class AutomationWorkspacePanel : CanvasLayer
{
    public event Action? CloseRequested;
    public event Action<string>? ControllerSelected;
    public event Action<string, FbdProgramDefinition>? ProgramChangedAndCompileRequested;
    public event Action<string, AssistedStrategyId>? AssistedStrategyRequested;
    public event Action<string>? SaveFbdTemplateRequested;
    public event Action<string>? LoadFbdTemplateRequested;

    // Supervisory / HMI / Commissioning events
    public event Action<string, PlcRunState>? ControllerRunStateRequested;
    public event Action<string, ControlOperationMode>? ControllerModeRequested;
    public event Action<string, OutputStopPolicy>? ControllerStopPolicyRequested;
    public event Action<string, double>? ControllerScanHzRequested;
    public event Action<string, ControlOperationMode>? EquipmentModeRequested;
    public event Action<string, string, SignalValue>? EquipmentManualCommandRequested;
    public event Action<string>? AlarmAckRequested;
    public event Action? AlarmAckAllRequested;
    public event Action<bool>? CommissioningModeToggled;
    public event Action<string, SignalValue>? CommissioningForceTagRequested;
    public event Action<string>? CommissioningReleaseTagRequested;
    public event Action? CommissioningClearAllRequested;

    // M4 Challenges events
    public event Action<AutomationChallengeId, bool>? LoadAutomationChallengeRequested;
    public event Action<AutomationChallengeId>? EvaluateAutomationChallengeRequested;

    private UiLanguage _lang = UiLanguage.PtBr;
    private IndustrialProject? _project;
    private IndustrialCatalog? _catalog;
    private AutomationExecutionEngine? _engine;
    private string? _selectedControllerId;
    private TransactionalFbdEditor? _fbdEditor;
    private FbdProgramDefinition? _workingProgram;
    private string? _selectedBlockId;
    private IReadOnlyList<ProgramCompileDiagnostic> _lastCompileDiags = [];
    private List<FbdBlockDescriptor> _filteredBlocks = [];
    private List<string> _availableTags = [];
    private AutomationChallengeId _selectedChallenge = AutomationChallengeId.A01_PermissivePumpStart;

    // UI Controls
    private PanelContainer _backdrop = null!;
    private Label _headerTitleLbl = null!;
    private Button _btnClose = null!;
    private TabContainer _mainTabs = null!;
    private Label _panelStatusLbl = null!;

    // Tab 0 — FBD Editor
    private OptionButton _ctrlDropdown = null!;
    private Button _btnFbdUndo = null!;
    private Button _btnFbdRedo = null!;
    private Button _btnFbdFit = null!;
    private OptionButton _strategyDropdown = null!;
    private Button _btnGenStrategy = null!;
    private Button _btnSaveTpl = null!;
    private Button _btnLoadTpl = null!;
    private Button _btnCompilePromote = null!;
    private LineEdit _blkSearch = null!;
    private OptionButton _blkCatDropdown = null!;
    private ItemList _blkCatalogList = null!;
    private Button _btnAddBlock = null!;
    private Button _btnDupBlock = null!;
    private Button _btnDelBlock = null!;
    private FbdEditorCanvasControl _fbdCanvas = null!;
    private Label _blkInfoLbl = null!;
    private LineEdit _editBlkLabel = null!;
    private LineEdit _editBlkComment = null!;
    private OptionButton _editTagPicker = null!;
    private LineEdit _editTagManual = null!;
    private OptionButton _editSecTagPicker = null!;
    private SpinBox _editParamA = null!;
    private Label _editParamALbl = null!;
    private SpinBox _editParamB = null!;
    private Label _editParamBLbl = null!;
    private SpinBox _editParamC = null!;
    private Label _editParamCLbl = null!;
    private CheckButton _editParamBool = null!;
    private Button _btnApplyBlockParams = null!;
    private VBoxContainer _diagListBox = null!;

    // Tab 1 — ISA-101 HMI & Commissioning
    private PanelContainer _commissioningBanner = null!;
    private Label _commissioningBannerLbl = null!;
    private Button _btnExitCommissioning = null!;
    private Label _hmiKpiLbl = null!;
    private CheckButton _chkCommissioning = null!;
    private VBoxContainer _hmiControllersBox = null!;
    private VBoxContainer _hmiEquipBox = null!;
    private HmiTrendChartControl _trendChart = null!;
    private Label _alarmSummaryLbl = null!;
    private Button _btnAckAll = null!;
    private VBoxContainer _alarmListBox = null!;
    private OptionButton _forceTagDropdown = null!;
    private LineEdit _forceValEdit = null!;
    private Button _btnForceApply = null!;
    private Button _btnForceRelease = null!;
    private Button _btnForceClearAll = null!;
    private Label _commissioningLogLbl = null!;

    // Tab 2 — M4 Challenges
    private ItemList _m4ChallengeList = null!;
    private Label _m4ChallengeBriefLbl = null!;
    private Label _m4ChallengeEvalLbl = null!;
    private Button _btnLoadChStarter = null!;
    private Button _btnLoadChRef = null!;
    private Button _btnEvalCh = null!;

    private StyleBoxFlat _bgPanel = null!;
    private StyleBoxFlat _subPanel = null!;
    private StyleBoxFlat _btnNorm = null!;
    private StyleBoxFlat _btnAct = null!;
    private StyleBoxFlat _btnWarn = null!;

    public bool IsPanelVisible => _backdrop is not null && _backdrop.Visible;
    public int ActiveTabIndex => _mainTabs?.CurrentTab ?? 0;

    public override void _Ready()
    {
        Layer = 14;
        BuildStyles();
        BuildLayout();
        SetPanelVisible(false);
    }

    public void SetPanelVisible(bool visible)
    {
        if (_backdrop is not null) _backdrop.Visible = visible;
    }

    public void SelectMainTab(int tabIdx)
    {
        if (_mainTabs is not null && tabIdx >= 0 && tabIdx < _mainTabs.GetTabCount())
            _mainTabs.CurrentTab = tabIdx;
    }

    public void SetLanguage(UiLanguage lang)
    {
        _lang = lang;
        ApplyLocalization();
        RefreshBlockCatalogList();
        PopulateM4Challenges();
    }

    public void SetPanelStatus(string msg)
    {
        if (_panelStatusLbl is not null) _panelStatusLbl.Text = msg;
    }

    public void BindContext(
        IndustrialProject project,
        IndustrialCatalog catalog,
        AutomationExecutionEngine? engine,
        string? preferredControllerId = null,
        IReadOnlyList<ProgramCompileDiagnostic>? compileDiags = null)
    {
        _project = project;
        _catalog = catalog;
        _engine = engine;
        _lastCompileDiags = compileDiags ?? [];

        List<ProjectEquipment> plcs = project.Equipments
            .Where(e => catalog.TryGetItem(e.CatalogId, out CatalogItemDefinition c) && c.PhysicalRole == PhysicalEquipmentRole.Controller)
            .OrderBy(e => e.Id.Value, StringComparer.Ordinal)
            .ToList();

        _ctrlDropdown.Clear();
        for (int i = 0; i < plcs.Count; i++)
        {
            double hz = project.ControllerConfigs.TryGetValue(plcs[i].Id.Value, out ControllerProjectConfig? cfg) ? cfg.ScanHz : 5.0;
            _ctrlDropdown.AddItem($"{plcs[i].DisplayName} [{plcs[i].Id.Value}] ({hz:F0} Hz)");
            _ctrlDropdown.SetItemMetadata(i, plcs[i].Id.Value);
        }

        RefreshAvailableTagList();

        if (plcs.Count == 0)
        {
            _selectedControllerId = null;
            _workingProgram = null;
            _fbdEditor = null;
            _fbdCanvas.SetProgram(null);
        }
        else
        {
            int selIdx = 0;
            string? target = preferredControllerId ?? _selectedControllerId;
            if (!string.IsNullOrWhiteSpace(target))
            {
                int found = plcs.FindIndex(p => string.Equals(p.Id.Value, target, StringComparison.Ordinal));
                if (found >= 0) selIdx = found;
            }
            _ctrlDropdown.Selected = selIdx;
            LoadSelectedControllerProgram(plcs[selIdx].Id.Value);
        }

        RefreshCompileDiagnosticsList();
        RefreshHmiSnapshot(rebuildControls: true);
    }

    public void RefreshLiveTelemetryOnly()
    {
        if (!IsPanelVisible || _engine is null) return;

        VirtualControllerRuntime? liveCtrl = _selectedControllerId is not null ? _engine.GetController(_selectedControllerId) : null;
        if (_mainTabs.CurrentTab == 0)
        {
            _fbdCanvas.RefreshOnlineOverlay(liveCtrl, _engine.Registry, onlineMonitorActive: liveCtrl is not null);
        }
        else if (_mainTabs.CurrentTab == 1)
        {
            RefreshHmiSnapshot(rebuildControls: true);
        }
    }

    public void ShowCompileDiagnostics(IReadOnlyList<ProgramCompileDiagnostic> diags)
    {
        _lastCompileDiags = diags;
        VirtualControllerRuntime? liveCtrl = _selectedControllerId is not null ? _engine?.GetController(_selectedControllerId) : null;
        _fbdCanvas.SetProgram(_workingProgram, _selectedBlockId, _lastCompileDiags, liveCtrl, _engine?.Registry, liveCtrl is not null);
        RefreshCompileDiagnosticsList();
    }

    public void SelectM4ChallengeInUi(AutomationChallengeId id)
    {
        _selectedChallenge = id;
        for (int i = 0; i < AutomationChallengeLibrary.All.Count; i++)
        {
            if (AutomationChallengeLibrary.All[i].Id == id)
            {
                _m4ChallengeList.Select(i);
                break;
            }
        }
        RefreshM4ChallengeBrief();
    }

    public void ShowM4ChallengeEvaluation(AutomationChallengeResult result)
    {
        if (_m4ChallengeEvalLbl is null) return;
        StringBuilder sb = new();
        sb.AppendLine(_lang == UiLanguage.PtBr ? result.SummaryPt : result.SummaryEn);
        foreach (AutomationChallengeCriterion c in result.Criteria)
        {
            string lbl = _lang == UiLanguage.PtBr ? c.LabelPt : c.LabelEn;
            sb.AppendLine($"{(c.Passed ? "[OK]" : "[  ]")} {lbl}: {c.MeasuredText}");
        }
        _m4ChallengeEvalLbl.Text = sb.ToString();
    }

    private void LoadSelectedControllerProgram(string controllerId)
    {
        _selectedControllerId = controllerId;
        if (_project is null) return;

        FbdProgramDefinition? existing = _project.FindProgramForController(controllerId);
        _workingProgram = existing is not null
            ? existing.DeepClone()
            : new FbdProgramDefinition($"prog.{controllerId}", $"Programa {controllerId}", boundControllerId: controllerId);
        _fbdEditor = new TransactionalFbdEditor(_workingProgram);
        _selectedBlockId = _workingProgram.Blocks.FirstOrDefault()?.BlockId;

        VirtualControllerRuntime? liveCtrl = _engine?.GetController(controllerId);
        _fbdCanvas.SetProgram(_workingProgram, _selectedBlockId, _lastCompileDiags, liveCtrl, _engine?.Registry, liveCtrl is not null);
        _fbdCanvas.FitViewToProgram();
        RefreshBlockInspector();
        SyncFbdUndoRedoButtons();
    }

    private void RefreshAvailableTagList()
    {
        _availableTags.Clear();
        if (_engine is not null)
        {
            foreach (SignalTagDefinition d in _engine.Registry.Definitions.OrderBy(d => d.TagId, StringComparer.Ordinal))
                _availableTags.Add(d.TagId);
        }
        else if (_project is not null && _catalog is not null)
        {
            foreach (ProjectEquipment eq in _project.Equipments.OrderBy(e => e.Id.Value, StringComparer.Ordinal))
            {
                if (!_catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat)) continue;
                switch (cat.PhysicalRole)
                {
                    case PhysicalEquipmentRole.Tank:
                        _availableTags.Add($"{eq.Id.Value}.level_m");
                        _availableTags.Add($"{eq.Id.Value}.fill_pct");
                        _availableTags.Add($"{eq.Id.Value}.volume_m3");
                        break;
                    case PhysicalEquipmentRole.Pump:
                        _availableTags.Add($"{eq.Id.Value}.running");
                        _availableTags.Add($"{eq.Id.Value}.fault");
                        _availableTags.Add($"{eq.Id.Value}.flow_m3h");
                        _availableTags.Add($"{eq.Id.Value}.power_kw");
                        _availableTags.Add($"{eq.Id.Value}.cmd_run");
                        _availableTags.Add($"{eq.Id.Value}.cmd_speed");
                        break;
                    case PhysicalEquipmentRole.Valve:
                        _availableTags.Add($"{eq.Id.Value}.opening");
                        _availableTags.Add($"{eq.Id.Value}.flow_m3h");
                        _availableTags.Add($"{eq.Id.Value}.cmd_open");
                        break;
                    case PhysicalEquipmentRole.Consumer:
                        _availableTags.Add($"{eq.Id.Value}.pressure_bar");
                        _availableTags.Add($"{eq.Id.Value}.delivered_m3h");
                        _availableTags.Add($"{eq.Id.Value}.unmet_m3h");
                        break;
                }
            }
        }

        _editTagPicker.Clear();
        _editTagPicker.AddItem("(nenhum)");
        _editSecTagPicker.Clear();
        _editSecTagPicker.AddItem("(nenhum)");
        _forceTagDropdown.Clear();
        foreach (string tag in _availableTags)
        {
            _editTagPicker.AddItem(tag);
            _editSecTagPicker.AddItem(tag);
            _forceTagDropdown.AddItem(tag);
        }
    }

    private void SyncFbdUndoRedoButtons()
    {
        if (_btnFbdUndo is not null) _btnFbdUndo.Disabled = !(_fbdEditor?.CanUndo ?? false);
        if (_btnFbdRedo is not null) _btnFbdRedo.Disabled = !(_fbdEditor?.CanRedo ?? false);
    }

    private void RefreshBlockInspector()
    {
        if (_workingProgram is null || string.IsNullOrWhiteSpace(_selectedBlockId)
            || !_workingProgram.TryGetBlock(_selectedBlockId, out FbdBlockNode? b))
        {
            _blkInfoLbl.Text = _lang == UiLanguage.PtBr ? "Selecione um bloco no canvas FBD." : "Select a block in the FBD canvas.";
            _btnApplyBlockParams.Disabled = true;
            return;
        }

        FbdBlockDescriptor sig = FbdBlockCatalog.Get(b.Kind);
        _btnApplyBlockParams.Disabled = false;
        _blkInfoLbl.Text = $"[{sig.Category}] {(_lang == UiLanguage.PtBr ? sig.DisplayNamePt : sig.DisplayNameEn)}\nID: {b.BlockId} • Code: {sig.Code}";

        _editBlkLabel.Text = b.Label;
        _editBlkComment.Text = b.Comment;
        _editTagManual.Text = b.Parameters.TagId ?? "";
        SelectTagInPicker(_editTagPicker, b.Parameters.TagId);
        SelectTagInPicker(_editSecTagPicker, b.Parameters.SecondaryTagId);

        _editParamBool.Visible = b.Kind is FbdBlockKind.ConstBool or FbdBlockKind.OnOffControl;
        _editParamBool.Text = b.Kind == FbdBlockKind.OnOffControl ? "Ação Reversa (Encher)" : "Constante TRUE";
        _editParamBool.SetPressedNoSignal(b.Kind == FbdBlockKind.OnOffControl ? b.Parameters.ReverseActing : b.Parameters.BoolConst);

        _editParamALbl.Visible = _editParamA.Visible = true;
        _editParamBLbl.Visible = _editParamB.Visible = false;
        _editParamCLbl.Visible = _editParamC.Visible = false;

        switch (b.Kind)
        {
            case FbdBlockKind.ConstReal:
                _editParamALbl.Text = "Valor REAL:"; _editParamA.MinValue = -10000; _editParamA.MaxValue = 10000; _editParamA.Step = 0.5; _editParamA.SetValueNoSignal(b.Parameters.RealConst);
                break;
            case FbdBlockKind.ConstInt:
                _editParamALbl.Text = "Valor INT:"; _editParamA.MinValue = -10000; _editParamA.MaxValue = 10000; _editParamA.Step = 1; _editParamA.SetValueNoSignal(b.Parameters.IntConst);
                break;
            case FbdBlockKind.Ton:
            case FbdBlockKind.Tof:
            case FbdBlockKind.Tp:
                _editParamALbl.Text = "Preset Time PT (s):"; _editParamA.MinValue = 0.1; _editParamA.MaxValue = 600.0; _editParamA.Step = 0.5; _editParamA.SetValueNoSignal(b.Parameters.PresetTimeSec);
                break;
            case FbdBlockKind.Ctu:
            case FbdBlockKind.Ctd:
                _editParamALbl.Text = "Preset Count PV:"; _editParamA.MinValue = 1; _editParamA.MaxValue = 10000; _editParamA.Step = 1; _editParamA.SetValueNoSignal(b.Parameters.PresetCount);
                break;
            case FbdBlockKind.Hysteresis:
            case FbdBlockKind.OnOffControl:
                _editParamALbl.Text = "Limite Baixo (Low):"; _editParamA.MinValue = -1000; _editParamA.MaxValue = 1000; _editParamA.Step = 1.0; _editParamA.SetValueNoSignal(b.Parameters.LowThreshold);
                _editParamBLbl.Visible = _editParamB.Visible = true;
                _editParamBLbl.Text = "Limite Alto (High):"; _editParamB.MinValue = -1000; _editParamB.MaxValue = 1000; _editParamB.Step = 1.0; _editParamB.SetValueNoSignal(b.Parameters.HighThreshold);
                break;
            case FbdBlockKind.PidDiscrete:
                _editParamALbl.Text = "Ganho Kp:"; _editParamA.MinValue = -50; _editParamA.MaxValue = 50; _editParamA.Step = 0.05; _editParamA.SetValueNoSignal(b.Parameters.Kp);
                _editParamBLbl.Visible = _editParamB.Visible = true;
                _editParamBLbl.Text = "Integral Ki (1/s):"; _editParamB.MinValue = -20; _editParamB.MaxValue = 20; _editParamB.Step = 0.02; _editParamB.SetValueNoSignal(b.Parameters.Ki);
                _editParamCLbl.Visible = _editParamC.Visible = true;
                _editParamCLbl.Text = "Derivativo Kd (s):"; _editParamC.MinValue = -20; _editParamC.MaxValue = 20; _editParamC.Step = 0.02; _editParamC.SetValueNoSignal(b.Parameters.Kd);
                break;
            default:
                _editParamALbl.Visible = _editParamA.Visible = false;
                break;
        }
    }

    private void SelectTagInPicker(OptionButton picker, string? tagId)
    {
        if (string.IsNullOrWhiteSpace(tagId)) { picker.Selected = 0; return; }
        for (int i = 1; i < picker.ItemCount; i++)
        {
            if (string.Equals(picker.GetItemText(i), tagId, StringComparison.Ordinal))
            {
                picker.Selected = i;
                return;
            }
        }
        picker.Selected = 0;
    }

    private void OnApplyBlockParamsClicked()
    {
        if (_fbdEditor is null || _workingProgram is null || string.IsNullOrWhiteSpace(_selectedBlockId)
            || !_workingProgram.TryGetBlock(_selectedBlockId, out FbdBlockNode? b)) return;

        string? tag = !string.IsNullOrWhiteSpace(_editTagManual.Text)
            ? _editTagManual.Text.Trim()
            : (_editTagPicker.Selected > 0 ? _editTagPicker.GetItemText(_editTagPicker.Selected) : null);
        string? secTag = _editSecTagPicker.Selected > 0 ? _editSecTagPicker.GetItemText(_editSecTagPicker.Selected) : null;

        FbdBlockParameters p = b.Parameters with { TagId = tag, SecondaryTagId = secTag };
        switch (b.Kind)
        {
            case FbdBlockKind.ConstBool: p = p with { BoolConst = _editParamBool.ButtonPressed }; break;
            case FbdBlockKind.ConstInt: p = p with { IntConst = (long)Math.Round(_editParamA.Value) }; break;
            case FbdBlockKind.ConstReal: p = p with { RealConst = _editParamA.Value }; break;
            case FbdBlockKind.Ton:
            case FbdBlockKind.Tof:
            case FbdBlockKind.Tp: p = p with { PresetTimeSec = _editParamA.Value }; break;
            case FbdBlockKind.Ctu:
            case FbdBlockKind.Ctd: p = p with { PresetCount = (long)Math.Round(_editParamA.Value) }; break;
            case FbdBlockKind.Hysteresis:
            case FbdBlockKind.OnOffControl:
                p = p with { LowThreshold = _editParamA.Value, HighThreshold = _editParamB.Value, ReverseActing = _editParamBool.ButtonPressed };
                break;
            case FbdBlockKind.PidDiscrete:
                p = p with { Kp = _editParamA.Value, Ki = _editParamB.Value, Kd = _editParamC.Value };
                break;
        }

        _fbdEditor.Execute(new UpdateFbdBlockCommand(b.BlockId, _editBlkLabel.Text.Trim(), _editBlkComment.Text.Trim(), p));
        RefreshCanvasFromEditor();
        SetPanelStatus($"Bloco {b.BlockId} atualizado (clique em 'Compilar & Promover' para aplicar ao CLP).");
    }

    private void RefreshCanvasFromEditor()
    {
        VirtualControllerRuntime? liveCtrl = _selectedControllerId is not null ? _engine?.GetController(_selectedControllerId) : null;
        _fbdCanvas.SetProgram(_workingProgram, _selectedBlockId, _lastCompileDiags, liveCtrl, _engine?.Registry, liveCtrl is not null);
        RefreshBlockInspector();
        SyncFbdUndoRedoButtons();
    }

    private void RefreshCompileDiagnosticsList()
    {
        foreach (Node ch in _diagListBox.GetChildren()) ch.QueueFree();
        if (_lastCompileDiags.Count == 0)
        {
            _diagListBox.AddChild(MakeLabel(_lang == UiLanguage.PtBr ? "✓ Sem erros de compilação FBD." : "✓ No FBD compile errors.", 10, "#75B996"));
            return;
        }
        int shown = Math.Min(12, _lastCompileDiags.Count);
        for (int i = 0; i < shown; i++)
        {
            ProgramCompileDiagnostic d = _lastCompileDiags[i];
            bool isErr = d.Severity == ProgramDiagnosticSeverity.Error;
            Button btn = MakeBtn($"[{(isErr ? "ERRO" : "AVISO")} {d.Code}] {(_lang == UiLanguage.PtBr ? d.MessagePt : d.MessageEn)}", () =>
            {
                if (!string.IsNullOrWhiteSpace(d.BlockId))
                {
                    _selectedBlockId = d.BlockId;
                    RefreshCanvasFromEditor();
                }
            });
            btn.Alignment = HorizontalAlignment.Left;
            btn.AutowrapMode = TextServer.AutowrapMode.WordSmart;
            btn.AddThemeFontSizeOverride("font_size", 10);
            btn.AddThemeColorOverride("font_color", isErr ? new Color("#F09A88") : new Color("#E0BD74"));
            _diagListBox.AddChild(btn);
        }
    }

    private void RefreshHmiSnapshot(bool rebuildControls)
    {
        bool commOn = _engine?.CommissioningModeActive ?? false;
        _commissioningBanner.Visible = commOn;
        _chkCommissioning.SetPressedNoSignal(commOn);

        if (_engine is null)
        {
            _hmiKpiLbl.Text = _lang == UiLanguage.PtBr
                ? "Supervisório em espera — ative '▶ Teste ISC' na barra superior para operar a planta ao vivo."
                : "Supervisory standby — click '▶ Test ISC' on the top bar to operate the plant live.";
            return;
        }

        int unacked = _engine.AlarmManager.Alarms.Values.Count(a => a.State is AlarmLifecycleState.ActiveUnacked or AlarmLifecycleState.ClearedUnacked);
        int activeAlarms = _engine.AlarmManager.Alarms.Values.Count(a => a.State is AlarmLifecycleState.ActiveUnacked or AlarmLifecycleState.ActiveAcked);
        double kw = _engine.LatestHydraulicResults.Values.Sum(r => UnitConversions.WattsToKilowatts(r.Audit.TotalElectricalPowerW));
        bool massOk = _engine.LatestHydraulicResults.Count == 0 || _engine.LatestHydraulicResults.Values.All(r => r.Audit.MassConservedWithinTolerance);
        int forcedCount = _engine.Registry.GetForcedTagIds().Count;

        _hmiKpiLbl.Text = _lang == UiLanguage.PtBr
            ? $"CLPs: {_engine.Controllers.Count} | Scans: {_engine.TotalLogicalScansExecuted} | Potência: {kw:F2} kW | Massa ISC: {(massOk ? "OK" : "ERR")} | Alarmes: {activeAlarms} ({unacked} ñ/rec) | Forçados: {forcedCount}"
            : $"PLCs: {_engine.Controllers.Count} | Scans: {_engine.TotalLogicalScansExecuted} | Power: {kw:F2} kW | ISC Mass: {(massOk ? "OK" : "ERR")} | Alarms: {activeAlarms} ({unacked} unack) | Forced: {forcedCount}";

        // 1. Update ISA-101 Trend Chart (auto-pick up to 4 most meaningful analog signals)
        List<HmiTrendChartControl.TrendSeries> series = [];
        Color[] palette = [new Color("#4DA3C8"), new Color("#65B38B"), new Color("#D49B4B"), new Color("#B582C2")];
        List<SignalTagDefinition> trendTags = _engine.Registry.Definitions
            .Where(d => d.PropertyKey is "tank_fill_pct" or "link_flow_m3h" or "node_pressure_bar" or "pump_power_kw")
            .Take(4)
            .ToList();
        for (int i = 0; i < trendTags.Count; i++)
        {
            SignalTagDefinition td = trendTags[i];
            (double lo, double hi) = td.PropertyKey switch
            {
                "tank_fill_pct" => (0.0, 100.0),
                "link_flow_m3h" => (0.0, 220.0),
                "node_pressure_bar" => (0.0, 6.0),
                _ => (0.0, 30.0)
            };
            series.Add(new HmiTrendChartControl.TrendSeries(td.DisplayName.Split(' ')[0], td.EngineeringUnit, palette[i % palette.Length], _engine.GetTrend(td.TagId), lo, hi));
        }
        _trendChart.SetTrends(_lang == UiLanguage.PtBr ? "Tendências de Processo ao Vivo (ISA-101)" : "Live Process Trends (ISA-101)", series);

        // 2. Commissioning / Arbitration log
        List<string> forced = _engine.Registry.GetForcedTagIds().ToList();
        List<ActuatorArbitrationRecord> arbs = _engine.Registry.LastArbitrations.Values.Take(4).ToList();
        StringBuilder commSb = new();
        commSb.AppendLine(forced.Count > 0 ? $"Sinais forçados ativos: {string.Join(", ", forced)}" : "Nenhum sinal forçado ativo.");
        foreach (ActuatorArbitrationRecord a in arbs)
        {
            commSb.AppendLine($"• {a.EquipmentId}.{a.PropertyKey}: {a.EffectiveMode} | {a.SourceActor} -> {(a.WasRejected ? $"REJ({a.RejectionReason})" : "OK")}");
        }
        _commissioningLogLbl.Text = commSb.ToString().TrimEnd();

        if (!rebuildControls) return;

        // 3. Controllers list (RUN/STOP/FAULT + Auto/Manual + Stop Policy)
        foreach (Node ch in _hmiControllersBox.GetChildren()) ch.QueueFree();
        foreach (VirtualControllerRuntime c in _engine.Controllers)
        {
            PanelContainer card = new();
            card.AddThemeStyleboxOverride("panel", _subPanel);
            VBoxContainer cv = new();
            card.AddChild(cv);

            Color stCol = c.RunState switch
            {
                PlcRunState.Run => new Color("#65C295"),
                PlcRunState.Stop => new Color("#D8A652"),
                _ => new Color("#E06D58")
            };
            cv.AddChild(MakeLabel($"{c.DisplayName} ({c.Hardware.ModelCode}) • {c.RunState} • {c.OperationMode} • {c.ScanHz:F0} Hz • Scans: {c.ExecutedScans}", 11, stCol.ToHtml(false)));

            HBoxContainer row = new();
            row.AddThemeConstantOverride("separation", 4);
            string cid = c.ControllerId;
            Button bRun = MakeBtn("RUN", () => ControllerRunStateRequested?.Invoke(cid, PlcRunState.Run));
            Button bStop = MakeBtn("STOP", () => ControllerRunStateRequested?.Invoke(cid, PlcRunState.Stop));
            Button bAuto = MakeBtn(c.OperationMode == ControlOperationMode.Auto ? "AUTO" : "MANUAL", () =>
                ControllerModeRequested?.Invoke(cid, c.OperationMode == ControlOperationMode.Auto ? ControlOperationMode.Manual : ControlOperationMode.Auto));
            Button bPol = MakeBtn(c.StopPolicy == OutputStopPolicy.SafeFallback ? "Stop:Safe" : "Stop:Hold", () =>
                ControllerStopPolicyRequested?.Invoke(cid, c.StopPolicy == OutputStopPolicy.SafeFallback ? OutputStopPolicy.HoldLast : OutputStopPolicy.SafeFallback));
            StyleBtn(bRun, c.RunState == PlcRunState.Run);
            StyleBtn(bStop, c.RunState == PlcRunState.Stop);
            StyleBtn(bAuto, c.OperationMode == ControlOperationMode.Auto);
            row.AddChild(bRun); row.AddChild(bStop); row.AddChild(bAuto); row.AddChild(bPol);
            cv.AddChild(row);
            _hmiControllersBox.AddChild(card);
        }

        // 4. Equipment Supervision (Manual vs Auto + Direct Commands + Live PV)
        foreach (Node ch in _hmiEquipBox.GetChildren()) ch.QueueFree();
        if (_project is not null && _catalog is not null)
        {
            int shownEq = 0;
            foreach (ProjectEquipment eq in _project.Equipments)
            {
                if (shownEq >= 12) break;
                if (!_catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat)) continue;
                if (cat.PhysicalRole is not (PhysicalEquipmentRole.Tank or PhysicalEquipmentRole.Pump or PhysicalEquipmentRole.Valve)) continue;
                shownEq++;

                HBoxContainer erow = new();
                erow.AddThemeConstantOverride("separation", 5);
                string eid = eq.Id.Value;
                ControlOperationMode mode = _engine.GetEquipmentMode(eid);

                string pvText = cat.PhysicalRole switch
                {
                    PhysicalEquipmentRole.Tank => $"{eq.DisplayName}: {_engine.Registry.Read($"{eid}.fill_pct").RealValue:F1}% ({_engine.Registry.Read($"{eid}.volume_m3").RealValue:F1} m³)",
                    PhysicalEquipmentRole.Pump => $"{eq.DisplayName}: {(_engine.Registry.Read($"{eid}.running").BoolValue ? "RUN" : "STOP")} | {_engine.Registry.Read($"{eid}.flow_m3h").RealValue:F1} m³/h | {_engine.Registry.Read($"{eid}.power_kw").RealValue:F1} kW",
                    _ => $"{eq.DisplayName}: {_engine.Registry.Read($"{eid}.opening").RealValue * 100:F0}% | {_engine.Registry.Read($"{eid}.flow_m3h").RealValue:F1} m³/h"
                };

                Label lbl = MakeLabel(pvText, 10, "#DCE5EE", wrap: false);
                lbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                erow.AddChild(lbl);

                if (cat.PhysicalRole is PhysicalEquipmentRole.Pump or PhysicalEquipmentRole.Valve)
                {
                    Button bMode = MakeBtn(mode == ControlOperationMode.Auto ? "AUTO" : "MAN", () =>
                        EquipmentModeRequested?.Invoke(eid, mode == ControlOperationMode.Auto ? ControlOperationMode.Manual : ControlOperationMode.Auto));
                    StyleBtn(bMode, mode == ControlOperationMode.Auto);
                    erow.AddChild(bMode);

                    if (cat.PhysicalRole == PhysicalEquipmentRole.Pump)
                    {
                        bool isRun = _engine.Registry.Read($"{eid}.running").BoolValue;
                        Button bCmd = MakeBtn(isRun ? "Parar" : "Ligar", () =>
                            EquipmentManualCommandRequested?.Invoke(eid, $"{eid}.cmd_run", SignalValue.FromBool(!isRun)));
                        erow.AddChild(bCmd);
                    }
                    else
                    {
                        double op = _engine.Registry.Read($"{eid}.opening").RealValue;
                        Button bCmd = MakeBtn(op > 0.5 ? "Fechar" : "Abrir", () =>
                            EquipmentManualCommandRequested?.Invoke(eid, $"{eid}.cmd_open", SignalValue.FromReal(op > 0.5 ? 0.0 : 1.0)));
                        erow.AddChild(bCmd);
                    }
                }
                _hmiEquipBox.AddChild(erow);
            }
        }

        // 5. Alarms list
        _alarmSummaryLbl.Text = _lang == UiLanguage.PtBr
            ? $"Alarmes: {activeAlarms} ativo(s) • {unacked} não reconhecido(s) • Histórico: {_engine.AlarmManager.History.Count}"
            : $"Alarms: {activeAlarms} active • {unacked} unacknowledged • History: {_engine.AlarmManager.History.Count}";

        foreach (Node ch in _alarmListBox.GetChildren()) ch.QueueFree();
        List<AlarmRecord> orderedAlarms = _engine.AlarmManager.Alarms.Values
            .OrderByDescending(a => a.State == AlarmLifecycleState.ActiveUnacked)
            .ThenByDescending(a => a.Severity)
            .Take(10)
            .ToList();

        if (orderedAlarms.Count == 0)
        {
            _alarmListBox.AddChild(MakeLabel(_lang == UiLanguage.PtBr ? "✓ Planta operando sem alarmes ativos." : "✓ Plant operating with zero active alarms.", 10, "#75B996"));
        }
        else
        {
            foreach (AlarmRecord a in orderedAlarms)
            {
                HBoxContainer arow = new();
                arow.AddThemeConstantOverride("separation", 4);
                Color ac = a.State switch
                {
                    AlarmLifecycleState.ActiveUnacked => new Color("#EC7A66"),
                    AlarmLifecycleState.ActiveAcked => new Color("#D9A854"),
                    AlarmLifecycleState.ClearedUnacked => new Color("#8EB4CE"),
                    _ => new Color("#7D8E9E")
                };
                string msg = _lang == UiLanguage.PtBr ? a.MessagePt : a.MessageEn;
                Label al = MakeLabel($"[{a.State}] {msg}", 10, ac.ToHtml(false), wrap: false);
                al.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                arow.AddChild(al);
                if (a.State is AlarmLifecycleState.ActiveUnacked or AlarmLifecycleState.ClearedUnacked)
                {
                    string key = a.AlarmKey;
                    arow.AddChild(MakeBtn("Ack", () => AlarmAckRequested?.Invoke(key)));
                }
                _alarmListBox.AddChild(arow);
            }
        }
    }

    private void PopulateBlockCategories()
    {
        _blkCatDropdown.Clear();
        _blkCatDropdown.AddItem("All");
        foreach (FbdBlockCategory c in Enum.GetValues<FbdBlockCategory>())
            _blkCatDropdown.AddItem(c.ToString());
        _blkCatDropdown.Selected = 0;
    }

    private void RefreshBlockCatalogList()
    {
        string q = _blkSearch?.Text?.Trim() ?? "";
        string catStr = _blkCatDropdown.Selected > 0 ? _blkCatDropdown.GetItemText(_blkCatDropdown.Selected) : "All";
        _filteredBlocks = FbdBlockCatalog.All.Where(s =>
            (catStr == "All" || s.Category.ToString() == catStr)
            && (string.IsNullOrEmpty(q)
                || s.DisplayNamePt.Contains(q, StringComparison.OrdinalIgnoreCase)
                || s.DisplayNameEn.Contains(q, StringComparison.OrdinalIgnoreCase)
                || s.Code.Contains(q, StringComparison.OrdinalIgnoreCase)
                || s.Kind.ToString().Contains(q, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        _blkCatalogList.Clear();
        foreach (FbdBlockDescriptor s in _filteredBlocks)
            _blkCatalogList.AddItem(_lang == UiLanguage.PtBr ? s.DisplayNamePt : s.DisplayNameEn);
        if (_filteredBlocks.Count > 0) _blkCatalogList.Select(0);
    }

    private void PopulateM4Challenges()
    {
        _m4ChallengeList.Clear();
        foreach (AutomationChallengeDefinition d in AutomationChallengeLibrary.All)
            _m4ChallengeList.AddItem(_lang == UiLanguage.PtBr ? d.TitlePt : d.TitleEn);
        _m4ChallengeList.Select(0);
        RefreshM4ChallengeBrief();
    }

    private void RefreshM4ChallengeBrief()
    {
        AutomationChallengeDefinition d = AutomationChallengeLibrary.GetDefinition(_selectedChallenge);
        _m4ChallengeBriefLbl.Text = _lang == UiLanguage.PtBr
            ? $"{d.TitlePt}\n\nObjetivo: {d.BriefPt}\n\nDica: {d.TipPt}\n(Desafio aberto — qualquer lógica FBD que atenda aos critérios físicos e de controle é aceita!)"
            : $"{d.TitleEn}\n\nObjective: {d.BriefEn}\n\nTip: {d.TipEn}\n(Open-ended — any valid FBD program satisfying physical & control criteria passes!)";
    }

    private void ApplyLocalization()
    {
        bool pt = _lang == UiLanguage.PtBr;
        _headerTitleLbl.Text = pt ? "AUTOMAÇÃO & CONTROLE M4 — EDITOR FBD & SUPERVISÓRIO ISA-101" : "M4 AUTOMATION & CONTROL — FBD EDITOR & ISA-101 HMI";
        _btnClose.Text = pt ? "Fechar (Voltar ao 3D)" : "Close (Back to 3D)";
        _mainTabs.SetTabTitle(0, pt ? "Editor FBD & Monitor Online" : "FBD Editor & Online Monitor");
        _mainTabs.SetTabTitle(1, pt ? "Supervisório HMI & Comissionamento" : "ISA-101 HMI & Commissioning");
        _mainTabs.SetTabTitle(2, pt ? "Desafios M4 (A01–A07)" : "M4 Challenges (A01–A07)");
        _btnCompilePromote.Text = pt ? "✓ Compilar & Promover" : "✓ Compile & Promote";
        _btnGenStrategy.Text = pt ? "Gerar Estratégia" : "Generate Strategy";
        _btnAddBlock.Text = pt ? "+ Adicionar Bloco" : "+ Add Block";
        _btnApplyBlockParams.Text = pt ? "Aplicar Parâmetros" : "Apply Parameters";
        _btnAckAll.Text = pt ? "Reconhecer Todos" : "Acknowledge All";
        _commissioningBannerLbl.Text = pt
            ? "⚠ MODO DE COMISSIONAMENTO VIRTUAL ATIVO — SINAIS FORÇADOS PARA TESTE (FORCES LIMPOS AO SAIR)"
            : "⚠ VIRTUAL COMMISSIONING MODE ACTIVE — FORCED TEST SIGNALS (CLEARED AUTOMATICALLY ON EXIT)";
        _btnExitCommissioning.Text = pt ? "Sair e Limpar Forçados" : "Exit & Clear Forces";
        _btnLoadChStarter.Text = pt ? "Carregar Base (Sem Lógica)" : "Load Starter (No Logic)";
        _btnLoadChRef.Text = pt ? "Carregar + Estratégia Ref." : "Load + Reference Strategy";
        _btnEvalCh.Text = pt ? "Avaliar Automação (CLP + ISC)" : "Evaluate Automation (PLC + ISC)";
    }

    private void BuildStyles()
    {
        _bgPanel = new StyleBoxFlat
        {
            BgColor = new Color(0.075f, 0.095f, 0.120f, 0.995f),
            BorderColor = new Color(0.32f, 0.39f, 0.47f, 0.95f),
            BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1,
            CornerRadiusBottomLeft = 5, CornerRadiusBottomRight = 5, CornerRadiusTopLeft = 5, CornerRadiusTopRight = 5,
            ContentMarginLeft = 10, ContentMarginRight = 10, ContentMarginTop = 8, ContentMarginBottom = 8
        };
        _subPanel = (StyleBoxFlat)_bgPanel.Duplicate();
        _subPanel.BgColor = new Color(0.105f, 0.130f, 0.160f, 0.96f);
        _subPanel.ContentMarginLeft = 6; _subPanel.ContentMarginRight = 6; _subPanel.ContentMarginTop = 5; _subPanel.ContentMarginBottom = 5;

        _btnNorm = new StyleBoxFlat
        {
            BgColor = new Color(0.150f, 0.185f, 0.225f, 0.96f),
            BorderColor = new Color(0.32f, 0.39f, 0.46f, 0.92f),
            BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1,
            CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3,
            ContentMarginLeft = 7, ContentMarginRight = 7, ContentMarginTop = 4, ContentMarginBottom = 4
        };
        _btnAct = (StyleBoxFlat)_btnNorm.Duplicate();
        _btnAct.BgColor = new Color(0.20f, 0.40f, 0.54f, 0.98f);
        _btnAct.BorderColor = new Color(0.76f, 0.64f, 0.35f, 1.0f);

        _btnWarn = (StyleBoxFlat)_btnNorm.Duplicate();
        _btnWarn.BgColor = new Color(0.45f, 0.31f, 0.12f, 0.98f);
        _btnWarn.BorderColor = new Color(0.86f, 0.64f, 0.26f, 1.0f);
    }

    private void StyleBtn(Button b, bool active)
    {
        b.AddThemeStyleboxOverride("normal", active ? _btnAct : _btnNorm);
        b.AddThemeStyleboxOverride("hover", _btnAct);
        b.AddThemeStyleboxOverride("pressed", _btnAct);
        b.AddThemeColorOverride("font_color", new Color("#EAF0F5"));
        b.AddThemeFontSizeOverride("font_size", 11);
    }

    private Button MakeBtn(string text, Action onClick)
    {
        Button b = new() { Text = text };
        StyleBtn(b, false);
        b.Pressed += onClick;
        return b;
    }

    private Label MakeLabel(string text, int size = 11, string colorHex = "#DCE4EC", bool wrap = true)
    {
        Label l = new()
        {
            Text = text,
            AutowrapMode = wrap ? TextServer.AutowrapMode.WordSmart : TextServer.AutowrapMode.Off
        };
        l.AddThemeFontSizeOverride("font_size", size);
        l.AddThemeColorOverride("font_color", new Color(colorHex));
        return l;
    }

    private void BuildLayout()
    {
        _backdrop = new PanelContainer { Name = "M4AutomationPanel" };
        _backdrop.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _backdrop.OffsetTop = 46;
        _backdrop.OffsetBottom = -30;
        _backdrop.OffsetLeft = 22;
        _backdrop.OffsetRight = -22;
        _backdrop.AddThemeStyleboxOverride("panel", _bgPanel);
        AddChild(_backdrop);

        VBoxContainer rootV = new();
        rootV.AddThemeConstantOverride("separation", 6);
        _backdrop.AddChild(rootV);

        // Header bar
        HBoxContainer hdrRow = new();
        hdrRow.AddThemeConstantOverride("separation", 8);
        _headerTitleLbl = MakeLabel("AUTOMAÇÃO & CONTROLE M4", 13, "#E5C67B", wrap: false);
        _headerTitleLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnClose = MakeBtn("Fechar (Voltar ao 3D)", () => CloseRequested?.Invoke());
        hdrRow.AddChild(_headerTitleLbl);
        hdrRow.AddChild(_btnClose);
        rootV.AddChild(hdrRow);

        _mainTabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        rootV.AddChild(_mainTabs);

        BuildFbdEditorTab();
        BuildHmiTab();
        BuildChallengesTab();

        _panelStatusLbl = MakeLabel("Selecione blocos, conecte portas e clique em 'Compilar & Promover'.", 10, "#9EB4C5", wrap: false);
        rootV.AddChild(_panelStatusLbl);

        PopulateBlockCategories();
        RefreshBlockCatalogList();
        PopulateM4Challenges();
        ApplyLocalization();
    }

    private void BuildFbdEditorTab()
    {
        VBoxContainer tab = new() { Name = "EditorFBD" };
        tab.AddThemeConstantOverride("separation", 6);
        _mainTabs.AddChild(tab);

        // Toolbar row
        HBoxContainer bar = new();
        bar.AddThemeConstantOverride("separation", 5);
        tab.AddChild(bar);

        bar.AddChild(MakeLabel("CLP:", 11, "#B8CAD8", wrap: false));
        _ctrlDropdown = new OptionButton { CustomMinimumSize = new Vector2(220, 0) };
        _ctrlDropdown.ItemSelected += idx =>
        {
            string cid = _ctrlDropdown.GetItemMetadata((int)idx).AsString();
            LoadSelectedControllerProgram(cid);
            ControllerSelected?.Invoke(cid);
        };
        bar.AddChild(_ctrlDropdown);

        _btnFbdUndo = MakeBtn("Desfazer", () => { if (_fbdEditor?.Undo().Succeeded == true) RefreshCanvasFromEditor(); });
        _btnFbdRedo = MakeBtn("Refazer", () => { if (_fbdEditor?.Redo().Succeeded == true) RefreshCanvasFromEditor(); });
        _btnFbdFit = MakeBtn("Enquadrar", () => _fbdCanvas.FitViewToProgram());
        bar.AddChild(_btnFbdUndo); bar.AddChild(_btnFbdRedo); bar.AddChild(_btnFbdFit);

        bar.AddChild(new VSeparator());
        _strategyDropdown = new OptionButton { CustomMinimumSize = new Vector2(210, 0) };
        foreach (AssistedStrategyDescriptor info in AutomationStrategyLibrary.AllStrategies)
            _strategyDropdown.AddItem($"{info.Code} — {info.NamePt}");
        bar.AddChild(_strategyDropdown);

        _btnGenStrategy = MakeBtn("Gerar Estratégia", () =>
        {
            if (_selectedControllerId is null) return;
            AssistedStrategyId sid = AutomationStrategyLibrary.AllStrategies[_strategyDropdown.Selected].Id;
            AssistedStrategyRequested?.Invoke(_selectedControllerId, sid);
        });
        _btnSaveTpl = MakeBtn("Salvar FBD", () => { if (_selectedControllerId is not null) SaveFbdTemplateRequested?.Invoke(_selectedControllerId); });
        _btnLoadTpl = MakeBtn("Carregar FBD", () => { if (_selectedControllerId is not null) LoadFbdTemplateRequested?.Invoke(_selectedControllerId); });
        _btnCompilePromote = MakeBtn("✓ Compilar & Promover", () =>
        {
            if (_selectedControllerId is not null && _workingProgram is not null)
                ProgramChangedAndCompileRequested?.Invoke(_selectedControllerId, _workingProgram.DeepClone());
        });
        StyleBtn(_btnCompilePromote, true);
        bar.AddChild(_btnGenStrategy); bar.AddChild(_btnSaveTpl); bar.AddChild(_btnLoadTpl); bar.AddChild(_btnCompilePromote);

        // 3-column workspace (Block Library | FBD Canvas | Inspector & Diagnostics)
        HBoxContainer body = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        body.AddThemeConstantOverride("separation", 8);
        tab.AddChild(body);

        // Left: Block Library
        VBoxContainer leftCol = new() { CustomMinimumSize = new Vector2(215, 0) };
        leftCol.AddThemeConstantOverride("separation", 4);
        body.AddChild(leftCol);

        _blkSearch = new LineEdit { PlaceholderText = "Buscar bloco FBD..." };
        _blkSearch.TextChanged += _ => RefreshBlockCatalogList();
        _blkCatDropdown = new OptionButton();
        _blkCatDropdown.ItemSelected += _ => RefreshBlockCatalogList();
        _blkCatalogList = new ItemList { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _btnAddBlock = MakeBtn("+ Adicionar Bloco", OnAddSelectedBlockClicked);
        HBoxContainer blkOps = new();
        blkOps.AddThemeConstantOverride("separation", 4);
        _btnDupBlock = MakeBtn("Duplicar", OnDuplicateSelectedBlockClicked);
        _btnDelBlock = MakeBtn("Remover", OnDeleteSelectedBlockClicked);
        blkOps.AddChild(_btnDupBlock); blkOps.AddChild(_btnDelBlock);

        leftCol.AddChild(_blkSearch);
        leftCol.AddChild(_blkCatDropdown);
        leftCol.AddChild(_blkCatalogList);
        leftCol.AddChild(_btnAddBlock);
        leftCol.AddChild(blkOps);

        // Center: Interactive FBD Canvas
        _fbdCanvas = new FbdEditorCanvasControl { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _fbdCanvas.BlockSelected += id => { _selectedBlockId = id; RefreshBlockInspector(); };
        _fbdCanvas.BlockMoved += (id, pos) => { _fbdEditor?.Execute(new MoveFbdBlockCommand(id, pos)); SyncFbdUndoRedoButtons(); };
        _fbdCanvas.WireCreateRequested += (sBlk, sPort, tBlk, tPort) =>
        {
            if (_fbdEditor is null) return;
            FbdEditResult res = _fbdEditor.Execute(new AddFbdWireCommand(sBlk, sPort, tBlk, tPort));
            SetPanelStatus(res.Message);
            RefreshCanvasFromEditor();
        };
        _fbdCanvas.WireDeleteRequested += wireId =>
        {
            if (_fbdEditor is null) return;
            _fbdEditor.Execute(new RemoveFbdWireCommand(wireId));
            RefreshCanvasFromEditor();
        };
        body.AddChild(_fbdCanvas);

        // Right: Parameter Inspector + Compile Diagnostics
        ScrollContainer rightScroll = new() { CustomMinimumSize = new Vector2(265, 0) };
        body.AddChild(rightScroll);
        VBoxContainer rightCol = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rightCol.AddThemeConstantOverride("separation", 5);
        rightScroll.AddChild(rightCol);

        _blkInfoLbl = MakeLabel("Selecione um bloco FBD.", 10, "#B8CAD8");
        rightCol.AddChild(_blkInfoLbl);
        rightCol.AddChild(MakeLabel("Rótulo / Comentário:", 10, "#9EB4C5"));
        _editBlkLabel = new LineEdit { PlaceholderText = "Rótulo" };
        _editBlkComment = new LineEdit { PlaceholderText = "Comentário técnico" };
        rightCol.AddChild(_editBlkLabel);
        rightCol.AddChild(_editBlkComment);

        rightCol.AddChild(MakeLabel("Tag Principal (SignalRegistry):", 10, "#9EB4C5"));
        _editTagPicker = new OptionButton();
        _editTagPicker.ItemSelected += idx => { if (idx > 0) _editTagManual.Text = _editTagPicker.GetItemText((int)idx); };
        _editTagManual = new LineEdit { PlaceholderText = "ex: tk.001.fill_pct ou int.bool.x" };
        rightCol.AddChild(_editTagPicker);
        rightCol.AddChild(_editTagManual);

        rightCol.AddChild(MakeLabel("Tag Secundária (ex: cmd_speed):", 10, "#9EB4C5"));
        _editSecTagPicker = new OptionButton();
        rightCol.AddChild(_editSecTagPicker);

        _editParamALbl = MakeLabel("Parâmetro A:", 10, "#9EB4C5"); _editParamA = new SpinBox { AllowGreater = true, AllowLesser = true };
        _editParamBLbl = MakeLabel("Parâmetro B:", 10, "#9EB4C5"); _editParamB = new SpinBox { AllowGreater = true, AllowLesser = true };
        _editParamCLbl = MakeLabel("Parâmetro C:", 10, "#9EB4C5"); _editParamC = new SpinBox { AllowGreater = true, AllowLesser = true };
        _editParamBool = new CheckButton { Text = "Valor Booleano" };
        _btnApplyBlockParams = MakeBtn("Aplicar Parâmetros", OnApplyBlockParamsClicked);

        rightCol.AddChild(_editParamALbl); rightCol.AddChild(_editParamA);
        rightCol.AddChild(_editParamBLbl); rightCol.AddChild(_editParamB);
        rightCol.AddChild(_editParamCLbl); rightCol.AddChild(_editParamC);
        rightCol.AddChild(_editParamBool);
        rightCol.AddChild(_btnApplyBlockParams);

        rightCol.AddChild(new HSeparator());
        rightCol.AddChild(MakeLabel("Diagnósticos de Compilação:", 11, "#E5C67B"));
        _diagListBox = new VBoxContainer();
        _diagListBox.AddThemeConstantOverride("separation", 4);
        rightCol.AddChild(_diagListBox);
    }

    private void BuildHmiTab()
    {
        VBoxContainer tab = new() { Name = "SupervisorioHMI" };
        tab.AddThemeConstantOverride("separation", 6);
        _mainTabs.AddChild(tab);

        // Explicit Virtual Commissioning Banner (visible ONLY when commissioning active)
        _commissioningBanner = new PanelContainer { Visible = false };
        _commissioningBanner.AddThemeStyleboxOverride("panel", _btnWarn);
        HBoxContainer bannerRow = new();
        bannerRow.AddThemeConstantOverride("separation", 8);
        _commissioningBannerLbl = MakeLabel("⚠ MODO DE COMISSIONAMENTO VIRTUAL ATIVO", 11, "#FFF2CE", wrap: false);
        _commissioningBannerLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnExitCommissioning = MakeBtn("Sair e Limpar Forçados", () => CommissioningModeToggled?.Invoke(false));
        bannerRow.AddChild(_commissioningBannerLbl);
        bannerRow.AddChild(_btnExitCommissioning);
        _commissioningBanner.AddChild(bannerRow);
        tab.AddChild(_commissioningBanner);

        // KPI Header strip
        HBoxContainer kpiRow = new();
        kpiRow.AddThemeConstantOverride("separation", 8);
        _hmiKpiLbl = MakeLabel("Supervisório ISA-101 aguardando execução...", 11, "#DCE5EE", wrap: false);
        _hmiKpiLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _chkCommissioning = new CheckButton { Text = "Comissionamento (Forçar Sinais)" };
        _chkCommissioning.Toggled += on => CommissioningModeToggled?.Invoke(on);
        kpiRow.AddChild(_hmiKpiLbl);
        kpiRow.AddChild(_chkCommissioning);
        tab.AddChild(kpiRow);

        // Split: Left (Controllers + Equipment Supervision) | Right (ISA-101 Trends + Alarms + Commissioning Force)
        HBoxContainer split = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        split.AddThemeConstantOverride("separation", 10);
        tab.AddChild(split);

        ScrollContainer leftScr = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.48f };
        split.AddChild(leftScr);
        VBoxContainer leftV = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        leftV.AddThemeConstantOverride("separation", 6);
        leftScr.AddChild(leftV);

        leftV.AddChild(MakeLabel("CONTROLADORES VIRTUAIS (RUN / STOP / AUTO-MANUAL)", 11, "#E5C67B"));
        _hmiControllersBox = new VBoxContainer();
        _hmiControllersBox.AddThemeConstantOverride("separation", 5);
        leftV.AddChild(_hmiControllersBox);

        leftV.AddChild(new HSeparator());
        leftV.AddChild(MakeLabel("SUPERVISÃO DE EQUIPAMENTOS (AUTO vs MANUAL)", 11, "#E5C67B"));
        _hmiEquipBox = new VBoxContainer();
        _hmiEquipBox.AddThemeConstantOverride("separation", 4);
        leftV.AddChild(_hmiEquipBox);

        VBoxContainer rightV = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.52f };
        rightV.AddThemeConstantOverride("separation", 6);
        split.AddChild(rightV);

        _trendChart = new HmiTrendChartControl { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.44f };
        rightV.AddChild(_trendChart);

        // Alarms panel
        PanelContainer alarmPanel = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill, SizeFlagsStretchRatio = 0.36f };
        alarmPanel.AddThemeStyleboxOverride("panel", _subPanel);
        VBoxContainer av = new();
        alarmPanel.AddChild(av);
        HBoxContainer ah = new();
        _alarmSummaryLbl = MakeLabel("Alarmes: 0 ativos", 11, "#E5C67B", wrap: false);
        _alarmSummaryLbl.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _btnAckAll = MakeBtn("Reconhecer Todos", () => AlarmAckAllRequested?.Invoke());
        ah.AddChild(_alarmSummaryLbl); ah.AddChild(_btnAckAll);
        av.AddChild(ah);

        ScrollContainer aScr = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _alarmListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _alarmListBox.AddThemeConstantOverride("separation", 3);
        aScr.AddChild(_alarmListBox);
        av.AddChild(aScr);
        rightV.AddChild(alarmPanel);

        // Commissioning Force Panel
        PanelContainer forcePanel = new();
        forcePanel.AddThemeStyleboxOverride("panel", _subPanel);
        VBoxContainer fv = new();
        forcePanel.AddChild(fv);
        fv.AddChild(MakeLabel("COMISSIONAMENTO VIRTUAL — FORÇAR SINAIS & ARBITRAGEM", 10, "#E5C67B"));
        HBoxContainer frow = new();
        frow.AddThemeConstantOverride("separation", 5);
        _forceTagDropdown = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _forceValEdit = new LineEdit { PlaceholderText = "Valor (ex: 5.0 ou true)", CustomMinimumSize = new Vector2(120, 0) };
        _btnForceApply = MakeBtn("Forçar", OnForceApplyClicked);
        _btnForceRelease = MakeBtn("Liberar", () => { if (_forceTagDropdown.Selected >= 0) CommissioningReleaseTagRequested?.Invoke(_forceTagDropdown.GetItemText(_forceTagDropdown.Selected)); });
        _btnForceClearAll = MakeBtn("Limpar Tudo", () => CommissioningClearAllRequested?.Invoke());
        frow.AddChild(_forceTagDropdown); frow.AddChild(_forceValEdit); frow.AddChild(_btnForceApply); frow.AddChild(_btnForceRelease); frow.AddChild(_btnForceClearAll);
        fv.AddChild(frow);
        _commissioningLogLbl = MakeLabel("Nenhum sinal forçado ativo.", 10, "#9EB4C5");
        fv.AddChild(_commissioningLogLbl);
        rightV.AddChild(forcePanel);
    }

    private void BuildChallengesTab()
    {
        HBoxContainer tab = new() { Name = "DesafiosM4" };
        tab.AddThemeConstantOverride("separation", 10);
        _mainTabs.AddChild(tab);

        _m4ChallengeList = new ItemList { CustomMinimumSize = new Vector2(310, 0) };
        _m4ChallengeList.ItemSelected += idx =>
        {
            _selectedChallenge = AutomationChallengeLibrary.All[(int)idx].Id;
            RefreshM4ChallengeBrief();
        };
        tab.AddChild(_m4ChallengeList);

        VBoxContainer right = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 8);
        tab.AddChild(right);

        _m4ChallengeBriefLbl = MakeLabel("", 12, "#DCE5EE");
        right.AddChild(_m4ChallengeBriefLbl);

        HBoxContainer btns = new();
        btns.AddThemeConstantOverride("separation", 6);
        _btnLoadChStarter = MakeBtn("Carregar Base (Sem Lógica)", () => LoadAutomationChallengeRequested?.Invoke(_selectedChallenge, false));
        _btnLoadChRef = MakeBtn("Carregar + Estratégia Ref.", () => LoadAutomationChallengeRequested?.Invoke(_selectedChallenge, true));
        _btnEvalCh = MakeBtn("Avaliar Automação (CLP + ISC)", () => EvaluateAutomationChallengeRequested?.Invoke(_selectedChallenge));
        StyleBtn(_btnEvalCh, true);
        btns.AddChild(_btnLoadChStarter); btns.AddChild(_btnLoadChRef); btns.AddChild(_btnEvalCh);
        right.AddChild(btns);

        PanelContainer resPanel = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        resPanel.AddThemeStyleboxOverride("panel", _subPanel);
        _m4ChallengeEvalLbl = MakeLabel("Clique em 'Avaliar Automação' para rodar a verificação determinística CLP + ISC.", 11, "#B8CAD8");
        resPanel.AddChild(_m4ChallengeEvalLbl);
        right.AddChild(resPanel);
    }

    private void OnAddSelectedBlockClicked()
    {
        if (_fbdEditor is null || _workingProgram is null) return;
        int[] sel = _blkCatalogList.GetSelectedItems();
        if (sel.Length == 0 || sel[0] < 0 || sel[0] >= _filteredBlocks.Count) return;

        FbdBlockDescriptor sig = _filteredBlocks[sel[0]];
        int count = _workingProgram.Blocks.Count;
        Vec2D pos = new(40 + (count % 5) * 180, 40 + (count / 5) * 120);
        FbdEditResult res = _fbdEditor.Execute(new AddFbdBlockCommand(sig.Kind, pos, sig.Code));
        if (res.Succeeded)
        {
            _selectedBlockId = res.AffectedId;
            RefreshCanvasFromEditor();
            SetPanelStatus($"Bloco {sig.Kind} adicionado ({res.AffectedId}).");
        }
    }

    private void OnDuplicateSelectedBlockClicked()
    {
        if (_fbdEditor is null || _workingProgram is null || string.IsNullOrWhiteSpace(_selectedBlockId)
            || !_workingProgram.TryGetBlock(_selectedBlockId, out FbdBlockNode b)) return;
        FbdEditResult res = _fbdEditor.Execute(new AddFbdBlockCommand(b.Kind, new Vec2D(b.Position2D.X + 40, b.Position2D.Y + 40), $"{b.Label}_2", b.Parameters with { }, b.Comment));
        if (res.Succeeded)
        {
            _selectedBlockId = res.AffectedId;
            RefreshCanvasFromEditor();
        }
    }

    private void OnDeleteSelectedBlockClicked()
    {
        if (_fbdEditor is null || string.IsNullOrWhiteSpace(_selectedBlockId)) return;
        FbdEditResult res = _fbdEditor.Execute(new RemoveFbdBlockCommand(_selectedBlockId));
        if (res.Succeeded)
        {
            _selectedBlockId = _workingProgram?.Blocks.FirstOrDefault()?.BlockId;
            RefreshCanvasFromEditor();
            SetPanelStatus(res.Message);
        }
    }

    private void OnForceApplyClicked()
    {
        if (_engine is null || _forceTagDropdown.Selected < 0) return;
        string tag = _forceTagDropdown.GetItemText(_forceTagDropdown.Selected);
        if (!_engine.Registry.TryGetIndex(tag, out int idx)) return;
        SignalDataType dt = _engine.Registry.Definitions[idx].DataType;
        string raw = _forceValEdit.Text.Trim();
        SignalValue val;
        if (dt == SignalDataType.Bool)
        {
            bool bv = raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw == "1";
            val = SignalValue.FromBool(bv, AutoSignalQuality.ForcedTest);
        }
        else if (dt == SignalDataType.Int)
        {
            long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long iv);
            val = SignalValue.FromInt(iv, AutoSignalQuality.ForcedTest);
        }
        else
        {
            double.TryParse(raw.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double rv);
            val = SignalValue.FromReal(rv, AutoSignalQuality.ForcedTest);
        }
        CommissioningForceTagRequested?.Invoke(tag, val);
    }
}
