using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Godot;
using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Game;

public enum WorkspaceMode
{
    M3Build = 0,
    M3Test = 1,
    M2Scenarios = 2,
    M11Demo = 3
}

public enum BuildToolKind
{
    Select = 0,
    Place = 1,
    Move = 2,
    Connect = 3
}

/// <summary>
/// Clean, restrained industrial 2D UI for the M3 Engineering Workspace (v0.4.0).
/// Strictly follows AIR Art Bible palette (dark slate #151A20, warm steel borders, generous center 3D viewport),
/// supports full PT-BR / EN localization, tabbed Catalog / Tools / Challenges / Inspector / 2D Flowsheet / BOM / Assistant.
/// </summary>
public partial class WorkspaceUiController : CanvasLayer
{
    // Top bar & mode events
    public event Action<WorkspaceMode>? WorkspaceModeRequested;
    public event Action<int>? AutomationPanelRequested;
    public event Action? LoadAutomatedShowcaseRequested;
    public event Action? NewEmptyProjectRequested;
    public event Action? LoadShowcaseProjectRequested;
    public event Action? DuplicateProjectRequested;
    public event Action? UndoRequested;
    public event Action? RedoRequested;
    public event Action? SaveProjectRequested;
    public event Action? LoadProjectRequested;
    public event Action<UiLanguage>? LanguageChanged;

    // Build tool & catalog events
    public event Action<BuildToolKind>? ActiveToolChanged;
    public event Action<string>? CatalogPlaceSelected;
    public event Action<string>? PipeCatalogSelected;
    public event Action<double>? SnapStepChanged;
    public event Action<bool>? GridVisibilityToggled;
    public event Action<double>? BuildElevationChanged;
    public event Action? RotateSelectedRequested;
    public event Action? DuplicateSelectedRequested;
    public event Action? DeleteSelectedRequested;
    public event Action? AddFacilityRequested;
    public event Action<int>? CameraQuickViewRequested;

    // Inspector & Test Mode events
    public event Action<string, string, double, double, EquipmentParameterOverrides>? ApplyEquipmentEditRequested;
    public event Action<bool>? TestPausedToggled;
    public event Action? TestSingleStepRequested;
    public event Action<double>? TestSpeedSelected;
    public event Action? TestResetRequested;
    public event Action? TestSaveExecutionRequested;
    public event Action? TestLoadExecutionRequested;
    public event Action<HydraulicVisualOverlayMode>? DataOverlaySelected;

    // Flowsheet, BOM, Assistant, Challenges events
    public event Action<string>? FocusEquipmentRequested;
    public event Action<string, Vec2D>? FlowsheetNodeMoved;
    public event Action? ExportBomCsvRequested;
    public event Action<EngineeringChallengeId>? LoadChallengeStarterRequested;
    public event Action<EngineeringChallengeId>? EvaluateChallengeRequested;

    private UiLanguage _lang = UiLanguage.PtBr;
    private WorkspaceMode _mode = WorkspaceMode.M3Build;
    private BuildToolKind _tool = BuildToolKind.Select;
    private IndustrialCatalog? _catalog;
    private List<CatalogItemDefinition> _filteredCatalog = [];
    private string? _selectedCatalogId;
    private string? _compareCatalogId;
    private string _selectedPipeCatalogId = "cat.pipe.steel_dn150";
    private EngineeringChallengeId _selectedChallenge = EngineeringChallengeId.C01_TankToTankTransfer;
    private ProjectEquipment? _inspectedEquipment;
    private double _snapStepM = 0.5;
    private double _buildElevM = 0.0;
    private bool _gridVisible = true;
    private bool _testPaused;
    private double _testSpeed = 1.0;
    private HydraulicVisualOverlayMode _overlay = HydraulicVisualOverlayMode.None;

    private Control _root = null!;
    private Label _titleLbl = null!;
    private Label _projectInfoLbl = null!;
    private Label _statusBarLbl = null!;
    private Button _btnModeBuild = null!;
    private Button _btnModeTest = null!;
    private Button _btnOpenFbd = null!;
    private Button _btnOpenHmi = null!;
    private Button _btnModeM2 = null!;
    private Button _btnModeDemo = null!;
    private Button _btnNewEmpty = null!;
    private Button _btnShowcase = null!;
    private Button _btnUndo = null!;
    private Button _btnRedo = null!;
    private Button _btnSaveProj = null!;
    private Button _btnLoadProj = null!;
    private Button _btnLang = null!;

    // Frame-stability caches to prevent redundant style/UI rebuilds on every simulation tick
    private string _lastHeaderHighlightKey = "";
    private string _lastInspectorKey = "";
    private string _lastBomKey = "";
    private string _lastAssistKey = "";

    // Left tabs
    private TabContainer _leftTabs = null!;
    private LineEdit _catSearch = null!;
    private OptionButton _catFamily = null!;
    private ItemList _catList = null!;
    private Label _catDetailLbl = null!;
    private OptionButton _catCompareDropdown = null!;
    private Label _catCompareLbl = null!;
    private Button _btnPlaceCatalog = null!;

    // Tools tab
    private Button _btnToolSelect = null!;
    private Button _btnToolPlace = null!;
    private Button _btnToolMove = null!;
    private Button _btnToolConnect = null!;
    private Button _btnActRotate = null!;
    private Button _btnActDup = null!;
    private Button _btnActDel = null!;
    private Button _btnAddFacility = null!;
    private OptionButton _pipeSpecDropdown = null!;
    private OptionButton _snapDropdown = null!;
    private OptionButton _elevDropdown = null!;
    private CheckButton _chkGrid = null!;
    private Label _toolHintLbl = null!;

    // Challenges tab
    private ItemList _challengeList = null!;
    private Label _challengeBriefLbl = null!;
    private Label _challengeEvalLbl = null!;
    private Button _btnLoadChallenge = null!;
    private Button _btnEvalChallenge = null!;

    // Right tabs
    private TabContainer _rightTabs = null!;
    private Label _inspCatalogLbl = null!;
    private LineEdit _editName = null!;
    private SpinBox _editElev = null!;
    private SpinBox _editYaw = null!;
    private SpinBox _editPrimaryVal = null!;
    private Label _editPrimaryLbl = null!;
    private CheckButton _editPumpRun = null!;
    private CheckButton _editPumpPower = null!;
    private Button _btnApplyEdit = null!;
    private Label _inspCalcLbl = null!;

    // Test controls inside Right Tab 1
    private VBoxContainer _testControlsBox = null!;
    private Button _btnTestPlayPause = null!;
    private Button _btnTestStep = null!;
    private Button _btnTestReset = null!;
    private Button _btnTestSaveExec = null!;
    private Button _btnTestLoadExec = null!;
    private Button[] _overlayBtns = Array.Empty<Button>();
    private Label _testSolverSummaryLbl = null!;

    // Flowsheet, BOM, Assistant
    private FlowsheetCanvasControl _flowsheet = null!;
    private Label _bomSummaryLbl = null!;
    private RichTextLabel _bomTableLbl = null!;
    private Button _btnExportBom = null!;
    private Label _assistSummaryLbl = null!;
    private VBoxContainer _assistListBox = null!;

    private StyleBoxFlat _panelBg = null!;
    private StyleBoxFlat _topBarBg = null!;
    private StyleBoxFlat _btnNorm = null!;
    private StyleBoxFlat _btnAct = null!;
    private StyleBoxFlat _btnHov = null!;

    public UiLanguage CurrentLanguage => _lang;
    public bool IsUiVisible => _root is not null && _root.Visible;
    public int ActiveRightTab => _rightTabs?.CurrentTab ?? 0;

    public void SelectRightTabAndNotify(int index)
    {
        SelectRightTab(index);
        _lastBomKey = "";
        _lastAssistKey = "";
    }

    public override void _Ready()
    {
        BuildStyles();
        BuildLayout();
    }

    public void InitializeCatalog(IndustrialCatalog catalog)
    {
        _catalog = catalog;
        PopulateCatalogFilters();
        PopulatePipeDropdown();
        RefreshCatalogList();
        PopulateChallengesList();
        ApplyLocalization();
    }

    public void SetUiVisible(bool visible)
    {
        if (_root is not null) _root.Visible = visible;
    }

    public void SetLanguage(UiLanguage lang)
    {
        _lang = lang;
        ApplyLocalization();
        RefreshCatalogList();
        RefreshChallengeBrief();
    }

    public void SelectLeftTab(int index) { if (_leftTabs is not null && index >= 0 && index < _leftTabs.GetTabCount()) _leftTabs.CurrentTab = index; }
    public void SelectRightTab(int index) { if (_rightTabs is not null && index >= 0 && index < _rightTabs.GetTabCount()) _rightTabs.CurrentTab = index; }
    public void SelectChallengeInUi(EngineeringChallengeId id)
    {
        _selectedChallenge = id;
        int idx = -1;
        for (int i = 0; i < EngineeringChallengeLibrary.All.Count; i++)
        {
            if (EngineeringChallengeLibrary.All[i].Id == id) { idx = i; break; }
        }
        if (idx >= 0 && _challengeList is not null) _challengeList.Select(idx);
        RefreshChallengeBrief();
    }
    public void SelectCatalogComparisonIndex(int dropdownIdx)
    {
        if (_catCompareDropdown is not null && dropdownIdx >= 0 && dropdownIdx < _catCompareDropdown.ItemCount)
        {
            _catCompareDropdown.Selected = dropdownIdx;
            UpdateCatalogComparison();
        }
    }

    public void SetStatusMessage(string msg)
    {
        if (_statusBarLbl is not null) _statusBarLbl.Text = msg;
    }

    public void SyncWorkspaceState(
        WorkspaceMode mode,
        BuildToolKind tool,
        IndustrialProject project,
        TransactionalProjectEditor editor,
        ProjectEquipment? selectedEquipment,
        bool testPaused,
        double testSpeed,
        HydraulicVisualOverlayMode overlay,
        string? connectPrompt)
    {
        _mode = mode;
        _tool = tool;
        _inspectedEquipment = selectedEquipment;
        _testPaused = testPaused;
        _testSpeed = testSpeed;
        _overlay = overlay;

        if (_projectInfoLbl is not null)
        {
            _projectInfoLbl.Text = $"{project.Name}  •  {project.Equipments.Count} eq | {project.Connections.Count} conn | {project.Facilities.Count} unid.";
        }

        if (_btnUndo is not null) _btnUndo.Disabled = !editor.CanUndo || mode == WorkspaceMode.M3Test;
        if (_btnRedo is not null) _btnRedo.Disabled = !editor.CanRedo || mode == WorkspaceMode.M3Test;
        if (_testControlsBox is not null) _testControlsBox.Visible = (mode == WorkspaceMode.M3Test);

        if (_toolHintLbl is not null)
        {
            string hint = !string.IsNullOrWhiteSpace(connectPrompt)
                ? connectPrompt!
                : (_lang == UiLanguage.PtBr
                    ? "Clique no 3D para usar a ferramenta ativa. R: girar 90° • Del: remover • Ctrl+Z/Y: desfazer/refazer."
                    : "Click in 3D to use active tool. R: rotate 90° • Del: remove • Ctrl+Z/Y: undo/redo.");
            if (_toolHintLbl.Text != hint) _toolHintLbl.Text = hint;
        }

        string inspKey = selectedEquipment is null
            ? "none"
            : $"{selectedEquipment.Id.Value}|{project.ProjectRevision}|{_lang}";
        if (_lastInspectorKey != inspKey)
        {
            _lastInspectorKey = inspKey;
            RefreshInspectorFields();
        }

        string hdrKey = $"{mode}|{tool}|{overlay}|{testPaused}|{_lang}";
        if (_lastHeaderHighlightKey != hdrKey)
        {
            _lastHeaderHighlightKey = hdrKey;
            UpdateButtonHighlights();
        }
    }

    public void UpdateDerivedViews(
        IndustrialProject project,
        IndustrialCatalog catalog,
        ProjectBomReport? bom,
        ProcessFlowsheetGraph? flowsheet,
        EngineeringAssistantReport? assistant,
        string? selectedEquipmentId,
        ProjectCompilationResult? compiled = null,
        IReadOnlyDictionary<string, HydraulicStepResult>? latestResults = null,
        double lastPhysicsTickMs = 0.0,
        bool forceAllTabs = true)
    {
        int activeRight = _rightTabs?.CurrentTab ?? 0;

        // 1. 2D Flowsheet (only redraw if visible or forced!)
        if (flowsheet is not null && (forceAllTabs || activeRight == 1))
        {
            _flowsheet?.SetGraph(flowsheet, selectedEquipmentId);
        }

        // 2. BOM (only rebuild when topology changed & visible or forced!)
        if (bom is not null && _bomSummaryLbl is not null && _bomTableLbl is not null && (forceAllTabs || activeRight == 2))
        {
            string bomKey = $"{project.TopologyRevision}|{bom.TotalEquipmentCount}|{bom.Lines.Count}|{_lang}";
            if (_lastBomKey != bomKey)
            {
                _lastBomKey = bomKey;
                _bomSummaryLbl.Text = _lang == UiLanguage.PtBr
                    ? $"Equip.: {bom.TotalEquipmentCount} ({bom.SimulatedEquipmentCount} sim. / {bom.StructuralEquipmentCount} estr.) | Tubos: {bom.TotalPipeLengthMeters:F1} m\nRef. fictícia: {bom.TotalFictionalReferenceCostCredits:N0} cr | Prazo máx.: {bom.MaxLeadTimeDays} d\n(Valores fictícios de referência — sem economia M5)"
                    : $"Equip.: {bom.TotalEquipmentCount} ({bom.SimulatedEquipmentCount} sim. / {bom.StructuralEquipmentCount} struct.) | Pipe: {bom.TotalPipeLengthMeters:F1} m\nFictional ref.: {bom.TotalFictionalReferenceCostCredits:N0} cr | Max lead: {bom.MaxLeadTimeDays} d\n(Fictional reference values — no M5 economy)";

                StringBuilder sb = new();
                foreach (BomLineItem l in bom.Lines)
                {
                    string tag = l.Category switch
                    {
                        BomItemCategory.CatalogSimulatedEquipment => "[SIM]",
                        BomItemCategory.CatalogStructuralEquipment => "[EST]",
                        BomItemCategory.ProceduralPiping => "[TUB]",
                        _ => "[CON]"
                    };
                    sb.AppendLine($"{tag} {l.Quantity:G} {l.Unit} × {l.CommercialModel}");
                    sb.AppendLine($"     {l.FictionalManufacturer} • Ref: {l.ExtendedReferencePriceCredits:N0} cr");
                }
                _bomTableLbl.Text = sb.ToString();
            }
        }

        // 3. Engineering Assistant (skip hidden tab & deduplicate identical diagnostics to eliminate QueueFree/Button churn!)
        if (assistant is not null && _assistSummaryLbl is not null && _assistListBox is not null && (forceAllTabs || activeRight == 3))
        {
            string assistKey = $"{assistant.IsReadyToSimulate}|{assistant.BlockingErrorCount}|{assistant.WarningCount}|{assistant.InfoCount}|{assistant.Diagnostics.Count}|{(assistant.Diagnostics.Count > 0 ? assistant.Diagnostics[0].Code : "")}|{_lang}";
            if (_lastAssistKey != assistKey)
            {
                _lastAssistKey = assistKey;
                _assistSummaryLbl.Text = _lang == UiLanguage.PtBr
                    ? $"Pronto p/ Simular: {(assistant.IsReadyToSimulate ? "SIM" : "NÃO")} | Erros: {assistant.BlockingErrorCount} | Avisos: {assistant.WarningCount} | Info: {assistant.InfoCount}"
                    : $"Ready to Simulate: {(assistant.IsReadyToSimulate ? "YES" : "NO")} | Errors: {assistant.BlockingErrorCount} | Warn: {assistant.WarningCount} | Info: {assistant.InfoCount}";

                foreach (Node ch in _assistListBox.GetChildren()) ch.QueueFree();
                int shown = Math.Min(assistant.Diagnostics.Count, 24);
                for (int i = 0; i < shown; i++)
                {
                    EngineeringDiagnostic d = assistant.Diagnostics[i];
                    string originTag = d.Origin == DiagnosticOrigin.TopologicalStatic ? "ESTÁTICO" : "SIMULAÇÃO";
                    string sevTag = d.Severity switch
                    {
                        DiagnosticSeverity.BlockingError => "ERRO",
                        DiagnosticSeverity.Warning => "AVISO",
                        _ => "INFO"
                    };
                    string msg = _lang == UiLanguage.PtBr ? d.MessagePt : d.MessageEn;
                    string sug = _lang == UiLanguage.PtBr ? d.SuggestionPt : d.SuggestionEn;

                    Button itemBtn = new()
                    {
                        Text = $"[{sevTag} | {originTag}] {msg}\n→ {sug}",
                        Alignment = HorizontalAlignment.Left,
                        AutowrapMode = TextServer.AutowrapMode.WordSmart,
                        CustomMinimumSize = new Vector2(0, 44)
                    };
                    itemBtn.AddThemeFontSizeOverride("font_size", 10);
                    itemBtn.AddThemeStyleboxOverride("normal", _btnNorm);
                    itemBtn.AddThemeStyleboxOverride("hover", _btnHov);
                    Color col = d.Severity switch
                    {
                        DiagnosticSeverity.BlockingError => new Color("#F2A08D"),
                        DiagnosticSeverity.Warning => new Color("#E5C47B"),
                        _ => new Color("#B9CBD9")
                    };
                    itemBtn.AddThemeColorOverride("font_color", col);
                    if (!string.IsNullOrWhiteSpace(d.TargetEquipmentId))
                    {
                        string targetId = d.TargetEquipmentId;
                        itemBtn.Pressed += () => FocusEquipmentRequested?.Invoke(targetId);
                    }
                    _assistListBox.AddChild(itemBtn);
                }
            }
        }

        // 4. Test Mode Live Solver Summary & Selected Equipment Calculated Fields (cheap text update)
        UpdateLiveCalculatedInspector(compiled, latestResults, lastPhysicsTickMs);
    }

    public void UpdateLiveInspectorOnly(
        ProjectCompilationResult? compiled,
        IReadOnlyDictionary<string, HydraulicStepResult>? latestResults,
        double lastPhysicsTickMs)
    {
        UpdateLiveCalculatedInspector(compiled, latestResults, lastPhysicsTickMs);
    }

    public void ShowChallengeEvaluation(ChallengeEvaluationResult result)
    {
        if (_challengeEvalLbl is null) return;
        StringBuilder sb = new();
        sb.AppendLine(_lang == UiLanguage.PtBr ? result.SummaryPt : result.SummaryEn);
        foreach (ChallengeCriterionResult c in result.Criteria)
        {
            string lbl = _lang == UiLanguage.PtBr ? c.LabelPt : c.LabelEn;
            sb.AppendLine($"{(c.Passed ? "[OK]" : "[  ]")} {lbl}: {c.MeasuredText}");
        }
        _challengeEvalLbl.Text = sb.ToString();
    }

    private void UpdateLiveCalculatedInspector(
        ProjectCompilationResult? compiled,
        IReadOnlyDictionary<string, HydraulicStepResult>? latestResults,
        double lastPhysicsTickMs)
    {
        if (_testSolverSummaryLbl is not null)
        {
            if (compiled?.Engine is not null && latestResults is not null && latestResults.Count > 0)
            {
                bool conv = latestResults.Values.All(r => r.Converged);
                bool cons = latestResults.Values.All(r => r.Audit.MassConservedWithinTolerance);
                double err = latestResults.Values.Max(r => Math.Abs(r.Audit.CumulativeMassBalanceErrorM3));
                double kw = latestResults.Values.Sum(r => UnitConversions.WattsToKilowatts(r.Audit.TotalElectricalPowerW));
                _testSolverSummaryLbl.Text =
                    $"ISC Tick: {compiled.Engine.Clock.Tick} ({compiled.Engine.Clock.ElapsedSeconds:F1}s • {_testSpeed:F0}×) | {(conv ? "OK" : "FAIL")}\n" +
                    $"Redes: {compiled.Engine.Networks.Count} | Nós: {compiled.TotalHydraulicNodes} | Links: {compiled.TotalHydraulicLinks}\n" +
                    $"Solve: {lastPhysicsTickMs:F2} ms | Massa: {(cons ? "OK" : "ERR")} ({err:E1} m³) | {kw:F2} kW";
            }
            else
            {
                _testSolverSummaryLbl.Text = _lang == UiLanguage.PtBr
                    ? "Modo Construção ativo — clique em 'Teste ISC M3' para simular sua planta."
                    : "Build Mode active — click 'Test ISC M3' to simulate your plant.";
            }
        }

        if (_inspCalcLbl is null) return;
        if (_inspectedEquipment is null)
        {
            _inspCalcLbl.Text = _lang == UiLanguage.PtBr ? "Selecione um equipamento no 3D ou Fluxograma 2D." : "Select an equipment in 3D or 2D Flowsheet.";
            return;
        }

        if (compiled is null || latestResults is null || latestResults.Count == 0
            || !compiled.BindingsByEquipmentId.TryGetValue(_inspectedEquipment.Id.Value, out CompiledEquipmentBinding? bind)
            || !latestResults.TryGetValue(bind.NetworkId, out HydraulicStepResult? step))
        {
            _inspCalcLbl.Text = _lang == UiLanguage.PtBr
                ? "(Resultados calculados disponíveis ao executar o Modo de Teste ISC)"
                : "(Calculated results populate live when running ISC Test Mode)";
            return;
        }

        StringBuilder sb = new();
        sb.AppendLine($"Rede ISC: {bind.NetworkId} (Somente Leitura)");
        if (bind.HydraulicNodeId is not null)
        {
            HydraulicTankResult? tk = step.Tanks.FirstOrDefault(t => t.NodeId == bind.HydraulicNodeId);
            if (tk is not null)
                sb.AppendLine($"Nível: {tk.LevelM:F2} m ({tk.FillFraction * 100:F1}%) | Vol: {tk.VolumeM3:F2}/{tk.CapacityM3:F1} m³ | ΔQ: {UnitConversions.FlowM3sToM3h(tk.NetInflowM3s):+0.0;-0.0} m³/h");

            HydraulicNodeResult? nd = step.Nodes.FirstOrDefault(n => n.NodeId == bind.HydraulicNodeId);
            if (nd is not null)
            {
                sb.AppendLine($"Carga H: {nd.HydraulicHeadM:F2} m | Pressão: {UnitConversions.PaToBar(nd.GaugePressurePa):F2} bar(g)");
                if (nd.RequestedDemandM3s > 0)
                    sb.AppendLine($"Demanda: {UnitConversions.FlowM3sToM3h(nd.DeliveredDemandM3s):F1} / {UnitConversions.FlowM3sToM3h(nd.RequestedDemandM3s):F1} m³/h");
            }
        }
        if (bind.HydraulicLinkId is not null)
        {
            HydraulicLinkResult? lk = step.Links.FirstOrDefault(l => l.LinkId == bind.HydraulicLinkId);
            if (lk is not null)
            {
                sb.AppendLine($"Vazão Q: {UnitConversions.FlowM3sToM3h(lk.FlowRateM3s):F1} m³/h | Vel: {lk.MeanVelocityMps:F2} m/s");
                if (lk.Kind == HydraulicLinkKind.Pump)
                    sb.AppendLine($"ΔH Bomba: {lk.PumpHeadGainM:F2} m | η: {lk.EfficiencyFraction * 100:F0}% | Elec: {UnitConversions.WattsToKilowatts(lk.ElectricalPowerW):F2} kW");
                else
                    sb.AppendLine($"Perda ΔH: {lk.HeadLossM:F2} m | Estado: {(lk.IsTopologicallyOpen ? "ABERTA" : "FECHADA")}");
            }
        }
        _inspCalcLbl.Text = sb.ToString().TrimEnd();
    }

    private void RefreshInspectorFields()
    {
        if (_inspCatalogLbl is null || _catalog is null) return;
        if (_inspectedEquipment is null || !_catalog.TryGetItem(_inspectedEquipment.CatalogId, out CatalogItemDefinition cat))
        {
            _inspCatalogLbl.Text = _lang == UiLanguage.PtBr ? "Nenhum equipamento selecionado." : "No equipment selected.";
            _editName.Text = "";
            _editElev.SetValueNoSignal(0.0);
            _editYaw.SetValueNoSignal(0.0);
            _btnApplyEdit.Disabled = true;
            return;
        }

        _btnApplyEdit.Disabled = false;
        string solverInf = _lang == UiLanguage.PtBr ? cat.SolverInfluencePt : cat.SolverInfluenceEn;
        _inspCatalogLbl.Text =
            $"[CATÁLOGO — SOMENTE LEITURA]\n" +
            $"{cat.CommercialModel}\n{cat.FictionalManufacturer} • {cat.DimensionsLabel} • DN{cat.NominalDiameterMm}\n" +
            $"ID: {_inspectedEquipment.Id.Value} | Unid.: {_inspectedEquipment.FacilityId}\n" +
            $"Física: {(cat.IsPhysicallySimulated ? solverInf : "Estrutural/Visual (BOM)")}";

        _editName.Text = _inspectedEquipment.DisplayName;
        _editElev.SetValueNoSignal(_inspectedEquipment.ElevationM);
        _editYaw.SetValueNoSignal(_inspectedEquipment.Transform.RotationDeg.Y);

        _editPumpRun.Visible = cat.PhysicalRole == PhysicalEquipmentRole.Pump;
        _editPumpPower.Visible = cat.PhysicalRole == PhysicalEquipmentRole.Pump;
        _editPrimaryLbl.Visible = true;
        _editPrimaryVal.Visible = true;

        switch (cat.PhysicalRole)
        {
            case PhysicalEquipmentRole.Tank:
                double cap = _inspectedEquipment.Parameters.TankCapacityOverrideM3 ?? (cat.TankDefaults!.CrossSectionAreaM2 * cat.TankDefaults.MaxHeightM);
                _editPrimaryLbl.Text = $"Vol. Inicial Tanque (m³, máx {cap:F1}):";
                _editPrimaryVal.MinValue = 0.0; _editPrimaryVal.MaxValue = cap; _editPrimaryVal.Step = 0.5;
                _editPrimaryVal.SetValueNoSignal(_inspectedEquipment.Parameters.TankInitialVolumeM3 ?? cat.TankDefaults!.InitialVolumeM3);
                break;
            case PhysicalEquipmentRole.Pump:
                _editPrimaryLbl.Text = "Velocidade Relativa Bomba (0,25–1,20):";
                _editPrimaryVal.MinValue = 0.25; _editPrimaryVal.MaxValue = 1.20; _editPrimaryVal.Step = 0.05;
                _editPrimaryVal.SetValueNoSignal(_inspectedEquipment.Parameters.PumpRelativeSpeed ?? 1.0);
                _editPumpRun.SetPressedNoSignal(_inspectedEquipment.Parameters.PumpInitialRunning ?? true);
                _editPumpPower.SetPressedNoSignal(_inspectedEquipment.Parameters.PumpPowered ?? true);
                break;
            case PhysicalEquipmentRole.Valve:
                _editPrimaryLbl.Text = "Abertura da Válvula (0%–100%):";
                _editPrimaryVal.MinValue = 0.0; _editPrimaryVal.MaxValue = 100.0; _editPrimaryVal.Step = 5.0;
                _editPrimaryVal.SetValueNoSignal((_inspectedEquipment.Parameters.ValveOpening ?? cat.ValveDefaults!.InitialOpening) * 100.0);
                break;
            case PhysicalEquipmentRole.Consumer:
                _editPrimaryLbl.Text = "Demanda Processo (m³/h):";
                _editPrimaryVal.MinValue = 0.0; _editPrimaryVal.MaxValue = 180.0; _editPrimaryVal.Step = 2.0;
                _editPrimaryVal.SetValueNoSignal(UnitConversions.FlowM3sToM3h(_inspectedEquipment.Parameters.ConsumerDemandM3s ?? cat.ConsumerDefaults!.InitialRequestedDemandM3s));
                break;
            case PhysicalEquipmentRole.Reservoir:
                _editPrimaryLbl.Text = "Carga Hidráulica Fixa (m):";
                _editPrimaryVal.MinValue = 0.0; _editPrimaryVal.MaxValue = 120.0; _editPrimaryVal.Step = 1.0;
                _editPrimaryVal.SetValueNoSignal(_inspectedEquipment.Parameters.ReservoirHeadM ?? cat.ReservoirDefaults!.InitialHeadM);
                break;
            default:
                _editPrimaryLbl.Visible = false;
                _editPrimaryVal.Visible = false;
                break;
        }
    }

    private void OnApplyEditClicked()
    {
        if (_inspectedEquipment is null || _catalog is null || !_catalog.TryGetItem(_inspectedEquipment.CatalogId, out CatalogItemDefinition cat))
            return;

        EquipmentParameterOverrides p = _inspectedEquipment.Parameters with { };
        switch (cat.PhysicalRole)
        {
            case PhysicalEquipmentRole.Tank:
                p = p with { TankInitialVolumeM3 = _editPrimaryVal.Value };
                break;
            case PhysicalEquipmentRole.Pump:
                p = p with { PumpRelativeSpeed = _editPrimaryVal.Value, PumpInitialRunning = _editPumpRun.ButtonPressed, PumpPowered = _editPumpPower.ButtonPressed };
                break;
            case PhysicalEquipmentRole.Valve:
                p = p with { ValveOpening = _editPrimaryVal.Value / 100.0 };
                break;
            case PhysicalEquipmentRole.Consumer:
                p = p with { ConsumerDemandM3s = UnitConversions.FlowM3hToM3s(_editPrimaryVal.Value) };
                break;
            case PhysicalEquipmentRole.Reservoir:
                p = p with { ReservoirHeadM = _editPrimaryVal.Value };
                break;
        }

        ApplyEquipmentEditRequested?.Invoke(_inspectedEquipment.Id.Value, _editName.Text, _editElev.Value, _editYaw.Value, p);
    }

    private void PopulateCatalogFilters()
    {
        if (_catalog is null || _catFamily is null) return;
        _catFamily.Clear();
        _catFamily.AddItem("All");
        foreach (string f in _catalog.Families)
        {
            if (f != "Piping") _catFamily.AddItem(f);
        }
        _catFamily.Selected = 0;

        _catCompareDropdown.Clear();
        _catCompareDropdown.AddItem("—");
        foreach (CatalogItemDefinition item in _catalog.GetPlaceableItems())
        {
            _catCompareDropdown.AddItem(item.CommercialModel);
        }
        _catCompareDropdown.Selected = 0;
    }

    private void PopulatePipeDropdown()
    {
        if (_catalog is null || _pipeSpecDropdown is null) return;
        _pipeSpecDropdown.Clear();
        IReadOnlyList<CatalogItemDefinition> pipes = _catalog.GetPipeCatalogItems();
        int defIdx = 0;
        for (int i = 0; i < pipes.Count; i++)
        {
            _pipeSpecDropdown.AddItem($"{pipes[i].CommercialModel} (Ref: {pipes[i].FictionalPriceCredits} cr/m)");
            _pipeSpecDropdown.SetItemMetadata(i, pipes[i].CatalogId);
            if (pipes[i].CatalogId == _selectedPipeCatalogId) defIdx = i;
        }
        _pipeSpecDropdown.Selected = defIdx;
    }

    private void RefreshCatalogList()
    {
        if (_catalog is null || _catList is null) return;
        string fam = _catFamily.Selected >= 0 ? _catFamily.GetItemText(_catFamily.Selected) : "All";
        _filteredCatalog = _catalog.Search(_catSearch?.Text, fam, placeableOnly: true).ToList();

        _catList.Clear();
        foreach (CatalogItemDefinition item in _filteredCatalog)
        {
            string nm = _lang == UiLanguage.PtBr ? item.DisplayNamePt : item.DisplayNameEn;
            string badge = item.IsPhysicallySimulated ? "●" : "○";
            _catList.AddItem($"{badge} {nm}");
        }

        if (_filteredCatalog.Count > 0)
        {
            int idx = _selectedCatalogId is not null ? _filteredCatalog.FindIndex(i => i.CatalogId == _selectedCatalogId) : 0;
            if (idx < 0) idx = 0;
            _catList.Select(idx);
            OnCatalogItemSelected(idx);
        }
    }

    private void OnCatalogItemSelected(long index)
    {
        if (index < 0 || index >= _filteredCatalog.Count) return;
        CatalogItemDefinition item = _filteredCatalog[(int)index];
        _selectedCatalogId = item.CatalogId;
        string inf = _lang == UiLanguage.PtBr ? item.SolverInfluencePt : item.SolverInfluenceEn;
        string ports = item.Ports.Count > 0 ? string.Join(", ", item.Ports.Select(p => $"{p.PortId}(DN{p.NominalDiameterMm})")) : "—";

        _catDetailLbl.Text =
            $"{item.CommercialModel}\n" +
            $"Fabr. fictício: {item.FictionalManufacturer}\n" +
            $"Dimensões: {item.DimensionsLabel} | DN{item.NominalDiameterMm}\n" +
            $"Portas: {ports}\n" +
            $"Simulado ISC: {(item.IsPhysicallySimulated ? "SIM" : "NÃO (Estrutural)")}\n" +
            $"Influência: {inf}\n" +
            $"Ref. fictícia: {item.FictionalPriceCredits:N0} cr | Prazo: {item.LeadTimeDays} d";

        UpdateCatalogComparison();
    }

    private void UpdateCatalogComparison()
    {
        if (_catalog is null || _catCompareLbl is null || _selectedCatalogId is null) return;
        if (_catCompareDropdown.Selected <= 0)
        {
            _catCompareLbl.Text = "";
            return;
        }
        IReadOnlyList<CatalogItemDefinition> placeable = _catalog.GetPlaceableItems();
        int idx = _catCompareDropdown.Selected - 1;
        if (idx < 0 || idx >= placeable.Count) return;

        CatalogItemDefinition a = _catalog.GetRequired(_selectedCatalogId);
        CatalogItemDefinition b = placeable[idx];
        _compareCatalogId = b.CatalogId;

        _catCompareLbl.Text =
            $"Comparação: {a.CommercialModel.Split(' ')[0]} vs {b.CommercialModel.Split(' ')[0]}\n" +
            $"DN: {a.NominalDiameterMm} vs {b.NominalDiameterMm} mm | Ref: {a.FictionalPriceCredits:N0} vs {b.FictionalPriceCredits:N0} cr\n" +
            $"Prazo: {a.LeadTimeDays}d vs {b.LeadTimeDays}d | Portas: {a.Ports.Count} vs {b.Ports.Count}";
    }

    private void PopulateChallengesList()
    {
        if (_challengeList is null) return;
        _challengeList.Clear();
        foreach (EngineeringChallengeDefinition ch in EngineeringChallengeLibrary.All)
        {
            _challengeList.AddItem(_lang == UiLanguage.PtBr ? ch.TitlePt : ch.TitleEn);
        }
        _challengeList.Select(0);
        RefreshChallengeBrief();
    }

    private void RefreshChallengeBrief()
    {
        if (_challengeBriefLbl is null) return;
        EngineeringChallengeDefinition ch = EngineeringChallengeLibrary.GetDefinition(_selectedChallenge);
        _challengeBriefLbl.Text = _lang == UiLanguage.PtBr
            ? $"{ch.TitlePt}\n\nObjetivo: {ch.BriefPt}\n\nDica: {ch.TipPt}\n(Solução aberta — construa livremente!)"
            : $"{ch.TitleEn}\n\nObjective: {ch.BriefEn}\n\nTip: {ch.TipEn}\n(Open-ended — design freely!)";
    }

    private void ApplyLocalization()
    {
        bool pt = _lang == UiLanguage.PtBr;
        if (_btnModeBuild is not null) _btnModeBuild.Text = pt ? "Construção M3" : "Build M3";
        if (_btnModeTest is not null) _btnModeTest.Text = pt ? "▶ Teste ISC" : "▶ Test ISC";
        if (_btnOpenFbd is not null) _btnOpenFbd.Text = pt ? "Editor FBD" : "FBD Editor";
        if (_btnOpenHmi is not null) _btnOpenHmi.Text = pt ? "Supervisório HMI" : "ISA-101 HMI";
        if (_btnModeM2 is not null) _btnModeM2.Text = pt ? "Cenários M2" : "M2 Scenarios";
        if (_btnModeDemo is not null) _btnModeDemo.Text = pt ? "Demo AIR" : "AIR Demo";
        if (_btnNewEmpty is not null) _btnNewEmpty.Text = pt ? "Novo Vazio" : "New Empty";
        if (_btnShowcase is not null) _btnShowcase.Text = pt ? "Piloto M4" : "M4 Pilot";
        if (_btnUndo is not null) _btnUndo.Text = pt ? "Desfazer" : "Undo";
        if (_btnRedo is not null) _btnRedo.Text = pt ? "Refazer" : "Redo";
        if (_btnSaveProj is not null) _btnSaveProj.Text = pt ? "Salvar" : "Save";
        if (_btnLoadProj is not null) _btnLoadProj.Text = pt ? "Carregar" : "Load";
        if (_btnLang is not null) _btnLang.Text = pt ? "PT-BR" : "EN";

        if (_leftTabs is not null)
        {
            _leftTabs.SetTabTitle(0, pt ? "Catálogo" : "Catalog");
            _leftTabs.SetTabTitle(1, pt ? "Ferramentas" : "3D Tools");
            _leftTabs.SetTabTitle(2, pt ? "Desafios" : "Challenges");
        }
        if (_rightTabs is not null)
        {
            _rightTabs.SetTabTitle(0, pt ? "Inspetor" : "Inspector");
            _rightTabs.SetTabTitle(1, pt ? "Fluxo 2D" : "2D PFD");
            _rightTabs.SetTabTitle(2, "BOM");
            _rightTabs.SetTabTitle(3, pt ? "Assistente" : "Assistant");
        }
        if (_btnPlaceCatalog is not null) _btnPlaceCatalog.Text = pt ? "+ Posicionar Selecionado no 3D" : "+ Place Selected in 3D";
        if (_btnApplyEdit is not null) _btnApplyEdit.Text = pt ? "Aplicar Alterações (Transacional)" : "Apply Changes (Transactional)";
        if (_btnExportBom is not null) _btnExportBom.Text = pt ? "Exportar BOM (.csv)" : "Export BOM (.csv)";
        if (_btnLoadChallenge is not null) _btnLoadChallenge.Text = pt ? "Carregar Base do Desafio" : "Load Challenge Starter";
        if (_btnEvalChallenge is not null) _btnEvalChallenge.Text = pt ? "Avaliar Projeto Atual (ISC)" : "Evaluate Current Plant (ISC)";
        if (_btnTestPlayPause is not null) _btnTestPlayPause.Text = _testPaused ? (pt ? "▶ Rodar" : "▶ Run") : (pt ? "❚❚ Pausar" : "❚❚ Pause");
    }

    private void UpdateButtonHighlights()
    {
        StyleBtn(_btnModeBuild, _mode == WorkspaceMode.M3Build);
        StyleBtn(_btnModeTest, _mode == WorkspaceMode.M3Test);
        StyleBtn(_btnModeM2, _mode == WorkspaceMode.M2Scenarios);
        StyleBtn(_btnModeDemo, _mode == WorkspaceMode.M11Demo);

        StyleBtn(_btnToolSelect, _tool == BuildToolKind.Select);
        StyleBtn(_btnToolPlace, _tool == BuildToolKind.Place);
        StyleBtn(_btnToolMove, _tool == BuildToolKind.Move);
        StyleBtn(_btnToolConnect, _tool == BuildToolKind.Connect);

        for (int i = 0; i < _overlayBtns.Length; i++)
        {
            StyleBtn(_overlayBtns[i], (int)_overlay == i);
        }
        ApplyLocalization();
    }

    private void BuildStyles()
    {
        _panelBg = new StyleBoxFlat
        {
            BgColor = new Color(0.085f, 0.105f, 0.128f, 0.90f),
            BorderColor = new Color(0.28f, 0.34f, 0.40f, 0.92f),
            BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1,
            CornerRadiusBottomLeft = 4, CornerRadiusBottomRight = 4, CornerRadiusTopLeft = 4, CornerRadiusTopRight = 4,
            ContentMarginLeft = 8, ContentMarginRight = 8, ContentMarginTop = 6, ContentMarginBottom = 6
        };
        _topBarBg = (StyleBoxFlat)_panelBg.Duplicate();
        _topBarBg.BgColor = new Color(0.070f, 0.088f, 0.110f, 0.94f);
        _topBarBg.CornerRadiusBottomLeft = 0; _topBarBg.CornerRadiusBottomRight = 0; _topBarBg.CornerRadiusTopLeft = 0; _topBarBg.CornerRadiusTopRight = 0;

        _btnNorm = new StyleBoxFlat
        {
            BgColor = new Color(0.145f, 0.180f, 0.215f, 0.96f),
            BorderColor = new Color(0.32f, 0.38f, 0.44f, 0.90f),
            BorderWidthBottom = 1, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1,
            CornerRadiusBottomLeft = 3, CornerRadiusBottomRight = 3, CornerRadiusTopLeft = 3, CornerRadiusTopRight = 3,
            ContentMarginLeft = 7, ContentMarginRight = 7, ContentMarginTop = 4, ContentMarginBottom = 4
        };
        _btnAct = (StyleBoxFlat)_btnNorm.Duplicate();
        _btnAct.BgColor = new Color(0.21f, 0.42f, 0.56f, 0.98f);
        _btnAct.BorderColor = new Color(0.76f, 0.64f, 0.35f, 1.0f);

        _btnHov = (StyleBoxFlat)_btnNorm.Duplicate();
        _btnHov.BgColor = new Color(0.19f, 0.24f, 0.29f, 0.98f);
    }

    private void StyleBtn(Button? b, bool active)
    {
        if (b is null) return;
        b.AddThemeStyleboxOverride("normal", active ? _btnAct : _btnNorm);
        b.AddThemeStyleboxOverride("hover", active ? _btnAct : _btnHov);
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
        _root = new Control { Name = "M3WorkspaceRoot" };
        _root.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        _root.MouseFilter = Control.MouseFilterEnum.Ignore;
        AddChild(_root);

        // 1. TOP TOOLBAR (42 px)
        PanelContainer topBar = new();
        topBar.SetAnchorsPreset(Control.LayoutPreset.TopWide);
        topBar.OffsetBottom = 42;
        topBar.AddThemeStyleboxOverride("panel", _topBarBg);
        _root.AddChild(topBar);

        HBoxContainer topRow = new() { Alignment = BoxContainer.AlignmentMode.Begin };
        topRow.AddThemeConstantOverride("separation", 6);
        topBar.AddChild(topRow);

        _titleLbl = MakeLabel("INDUSTRIAL EMPIRE 0.5", 13, "#E5C67B");
        _titleLbl.AutowrapMode = TextServer.AutowrapMode.Off;
        topRow.AddChild(_titleLbl);

        _btnModeBuild = MakeBtn("Construção M3", () => WorkspaceModeRequested?.Invoke(WorkspaceMode.M3Build));
        _btnModeTest = MakeBtn("▶ Teste ISC", () => WorkspaceModeRequested?.Invoke(WorkspaceMode.M3Test));
        _btnOpenFbd = MakeBtn("Editor FBD", () => AutomationPanelRequested?.Invoke(0));
        _btnOpenHmi = MakeBtn("Supervisório HMI", () => AutomationPanelRequested?.Invoke(1));
        _btnModeM2 = MakeBtn("Cenários M2", () => WorkspaceModeRequested?.Invoke(WorkspaceMode.M2Scenarios));
        _btnModeDemo = MakeBtn("Demo AIR", () => WorkspaceModeRequested?.Invoke(WorkspaceMode.M11Demo));
        topRow.AddChild(_btnModeBuild);
        topRow.AddChild(_btnModeTest);
        topRow.AddChild(_btnOpenFbd);
        topRow.AddChild(_btnOpenHmi);
        topRow.AddChild(_btnModeM2);
        topRow.AddChild(_btnModeDemo);

        topRow.AddChild(new VSeparator());
        _btnNewEmpty = MakeBtn("Novo Vazio", () => NewEmptyProjectRequested?.Invoke());
        _btnShowcase = MakeBtn("Piloto M4", () => LoadAutomatedShowcaseRequested?.Invoke());
        _btnUndo = MakeBtn("Desfazer", () => UndoRequested?.Invoke());
        _btnRedo = MakeBtn("Refazer", () => RedoRequested?.Invoke());
        _btnSaveProj = MakeBtn("Salvar", () => SaveProjectRequested?.Invoke());
        _btnLoadProj = MakeBtn("Carregar", () => LoadProjectRequested?.Invoke());
        topRow.AddChild(_btnNewEmpty);
        topRow.AddChild(_btnShowcase);
        topRow.AddChild(_btnUndo);
        topRow.AddChild(_btnRedo);
        topRow.AddChild(_btnSaveProj);
        topRow.AddChild(_btnLoadProj);

        Control spacer = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        topRow.AddChild(spacer);

        _projectInfoLbl = MakeLabel("Estação Piloto M3", 11, "#A8BCCB");
        _projectInfoLbl.AutowrapMode = TextServer.AutowrapMode.Off;
        topRow.AddChild(_projectInfoLbl);

        _btnLang = MakeBtn("PT-BR", () =>
        {
            SetLanguage(_lang == UiLanguage.PtBr ? UiLanguage.En : UiLanguage.PtBr);
            LanguageChanged?.Invoke(_lang);
        });
        topRow.AddChild(_btnLang);

        // 2. LEFT DOCK (288 px wide, leaves center wide open for 3D AIR viewport)
        PanelContainer leftPanel = new();
        leftPanel.SetAnchorsPreset(Control.LayoutPreset.LeftWide);
        leftPanel.OffsetTop = 48;
        leftPanel.OffsetBottom = -32;
        leftPanel.OffsetLeft = 8;
        leftPanel.OffsetRight = 296;
        leftPanel.AddThemeStyleboxOverride("panel", _panelBg);
        _root.AddChild(leftPanel);

        _leftTabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _leftTabs.AddThemeFontSizeOverride("font_size", 11);
        leftPanel.AddChild(_leftTabs);

        BuildCatalogTab();
        BuildToolsTab();
        BuildChallengesTab();

        // 3. RIGHT DOCK (312 px wide)
        PanelContainer rightPanel = new();
        rightPanel.SetAnchorsPreset(Control.LayoutPreset.RightWide);
        rightPanel.OffsetTop = 48;
        rightPanel.OffsetBottom = -32;
        rightPanel.OffsetLeft = -320;
        rightPanel.OffsetRight = -8;
        rightPanel.AddThemeStyleboxOverride("panel", _panelBg);
        _root.AddChild(rightPanel);

        _rightTabs = new TabContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _rightTabs.AddThemeFontSizeOverride("font_size", 11);
        rightPanel.AddChild(_rightTabs);

        BuildInspectorTab();
        BuildFlowsheetTab();
        BuildBomTab();
        BuildAssistantTab();

        // 4. BOTTOM STATUS BAR (26 px)
        PanelContainer botBar = new();
        botBar.SetAnchorsPreset(Control.LayoutPreset.BottomWide);
        botBar.OffsetTop = -26;
        botBar.AddThemeStyleboxOverride("panel", _topBarBg);
        _root.AddChild(botBar);

        _statusBarLbl = MakeLabel("M3 Engineering Workspace pronto • RMB: orbitar • MMB/WASD: mover • Roda: zoom • H: ocultar UI", 10, "#B7C6D4");
        botBar.AddChild(_statusBarLbl);
    }

    private void BuildCatalogTab()
    {
        VBoxContainer box = new() { Name = "Catálogo" };
        box.AddThemeConstantOverride("separation", 5);
        _leftTabs.AddChild(box);

        _catSearch = new LineEdit { PlaceholderText = "Buscar modelo / fabricante..." };
        _catSearch.AddThemeFontSizeOverride("font_size", 11);
        _catSearch.TextChanged += _ => RefreshCatalogList();
        box.AddChild(_catSearch);

        _catFamily = new OptionButton();
        _catFamily.AddThemeFontSizeOverride("font_size", 11);
        _catFamily.ItemSelected += _ => RefreshCatalogList();
        box.AddChild(_catFamily);

        _catList = new ItemList { CustomMinimumSize = new Vector2(0, 175), SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _catList.AddThemeFontSizeOverride("font_size", 11);
        _catList.ItemSelected += OnCatalogItemSelected;
        box.AddChild(_catList);

        _catDetailLbl = MakeLabel("Selecione um item do catálogo.", 10, "#D3DEE8");
        box.AddChild(_catDetailLbl);

        HBoxContainer cmpRow = new();
        cmpRow.AddChild(MakeLabel("Comparar:", 10, "#A0B2C2", wrap: false));
        _catCompareDropdown = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _catCompareDropdown.AddThemeFontSizeOverride("font_size", 10);
        _catCompareDropdown.ItemSelected += _ => UpdateCatalogComparison();
        cmpRow.AddChild(_catCompareDropdown);
        box.AddChild(cmpRow);

        _catCompareLbl = MakeLabel("", 10, "#BBD2E3");
        box.AddChild(_catCompareLbl);

        _btnPlaceCatalog = MakeBtn("+ Posicionar Selecionado no 3D", () =>
        {
            if (!string.IsNullOrWhiteSpace(_selectedCatalogId))
            {
                CatalogPlaceSelected?.Invoke(_selectedCatalogId);
            }
        });
        box.AddChild(_btnPlaceCatalog);
    }

    private void BuildToolsTab()
    {
        VBoxContainer box = new() { Name = "Ferramentas" };
        box.AddThemeConstantOverride("separation", 6);
        _leftTabs.AddChild(box);

        box.AddChild(MakeLabel("FERRAMENTA ATIVA NO 3D", 10, "#E5C67B"));
        GridContainer toolGrid = new() { Columns = 2 };
        toolGrid.AddThemeConstantOverride("h_separation", 4);
        toolGrid.AddThemeConstantOverride("v_separation", 4);
        _btnToolSelect = MakeBtn("Selecionar", () => ActiveToolChanged?.Invoke(BuildToolKind.Select));
        _btnToolPlace = MakeBtn("Posicionar", () => ActiveToolChanged?.Invoke(BuildToolKind.Place));
        _btnToolMove = MakeBtn("Mover 3D", () => ActiveToolChanged?.Invoke(BuildToolKind.Move));
        _btnToolConnect = MakeBtn("Conectar Portas", () => ActiveToolChanged?.Invoke(BuildToolKind.Connect));
        toolGrid.AddChild(_btnToolSelect);
        toolGrid.AddChild(_btnToolPlace);
        toolGrid.AddChild(_btnToolMove);
        toolGrid.AddChild(_btnToolConnect);
        box.AddChild(toolGrid);

        box.AddChild(MakeLabel("AÇÕES NO SELECIONADO", 10, "#E5C67B"));
        HBoxContainer actRow = new();
        _btnActRotate = MakeBtn("Girar 90°", () => RotateSelectedRequested?.Invoke());
        _btnActDup = MakeBtn("Duplicar", () => DuplicateSelectedRequested?.Invoke());
        _btnActDel = MakeBtn("Excluir", () => DeleteSelectedRequested?.Invoke());
        actRow.AddChild(_btnActRotate);
        actRow.AddChild(_btnActDup);
        actRow.AddChild(_btnActDel);
        box.AddChild(actRow);

        box.AddChild(MakeLabel("TUBULAÇÃO PADRÃO (CONECTAR)", 10, "#E5C67B"));
        _pipeSpecDropdown = new OptionButton();
        _pipeSpecDropdown.AddThemeFontSizeOverride("font_size", 10);
        _pipeSpecDropdown.ItemSelected += idx =>
        {
            _selectedPipeCatalogId = _pipeSpecDropdown.GetItemMetadata((int)idx).AsString();
            PipeCatalogSelected?.Invoke(_selectedPipeCatalogId);
        };
        box.AddChild(_pipeSpecDropdown);

        box.AddChild(MakeLabel("GRADE, SNAP E ELEVAÇÃO", 10, "#E5C67B"));
        _chkGrid = new CheckButton { Text = "Mostrar Grade 3D", ButtonPressed = true };
        _chkGrid.AddThemeFontSizeOverride("font_size", 11);
        _chkGrid.Toggled += v => { _gridVisible = v; GridVisibilityToggled?.Invoke(v); };
        box.AddChild(_chkGrid);

        HBoxContainer snapRow = new();
        snapRow.AddChild(MakeLabel("Snap:", 10, "#B8C7D4", wrap: false));
        _snapDropdown = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _snapDropdown.AddItem("0,5 m"); _snapDropdown.AddItem("1,0 m"); _snapDropdown.AddItem("2,0 m");
        _snapDropdown.Selected = 0;
        _snapDropdown.ItemSelected += idx =>
        {
            _snapStepM = idx == 0 ? 0.5 : (idx == 1 ? 1.0 : 2.0);
            SnapStepChanged?.Invoke(_snapStepM);
        };
        snapRow.AddChild(_snapDropdown);
        box.AddChild(snapRow);

        HBoxContainer elevRow = new();
        elevRow.AddChild(MakeLabel("Elevação Y:", 10, "#B8C7D4", wrap: false));
        _elevDropdown = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _elevDropdown.AddItem("0,0 m (Piso)"); _elevDropdown.AddItem("2,0 m"); _elevDropdown.AddItem("4,0 m (Mezanino)"); _elevDropdown.AddItem("6,0 m (Torre)");
        _elevDropdown.Selected = 0;
        _elevDropdown.ItemSelected += idx =>
        {
            _buildElevM = idx * 2.0;
            BuildElevationChanged?.Invoke(_buildElevM);
        };
        elevRow.AddChild(_elevDropdown);
        box.AddChild(elevRow);

        box.AddChild(MakeLabel("UNIDADES & CÂMERA", 10, "#E5C67B"));
        HBoxContainer projRow = new();
        _btnAddFacility = MakeBtn("+ Nova Unidade", () => AddFacilityRequested?.Invoke());
        Button btnDupProj = MakeBtn("Duplicar Proj.", () => DuplicateProjectRequested?.Invoke());
        projRow.AddChild(_btnAddFacility);
        projRow.AddChild(btnDupProj);
        box.AddChild(projRow);

        HBoxContainer camRow = new();
        camRow.AddChild(MakeBtn("Iso", () => CameraQuickViewRequested?.Invoke(0)));
        camRow.AddChild(MakeBtn("Inspeção", () => CameraQuickViewRequested?.Invoke(1)));
        camRow.AddChild(MakeBtn("Geral", () => CameraQuickViewRequested?.Invoke(2)));
        box.AddChild(camRow);

        _toolHintLbl = MakeLabel("", 10, "#9BB3C7");
        box.AddChild(_toolHintLbl);
    }

    private void BuildChallengesTab()
    {
        VBoxContainer box = new() { Name = "Desafios" };
        box.AddThemeConstantOverride("separation", 6);
        _leftTabs.AddChild(box);

        _challengeList = new ItemList { CustomMinimumSize = new Vector2(0, 128) };
        _challengeList.AddThemeFontSizeOverride("font_size", 11);
        _challengeList.ItemSelected += idx =>
        {
            _selectedChallenge = EngineeringChallengeLibrary.All[(int)idx].Id;
            RefreshChallengeBrief();
        };
        box.AddChild(_challengeList);

        _challengeBriefLbl = MakeLabel("", 10, "#D3DEE8");
        box.AddChild(_challengeBriefLbl);

        _btnLoadChallenge = MakeBtn("Carregar Base do Desafio", () => LoadChallengeStarterRequested?.Invoke(_selectedChallenge));
        _btnEvalChallenge = MakeBtn("Avaliar Projeto Atual (ISC)", () => EvaluateChallengeRequested?.Invoke(_selectedChallenge));
        box.AddChild(_btnLoadChallenge);
        box.AddChild(_btnEvalChallenge);

        _challengeEvalLbl = MakeLabel("Clique em 'Avaliar Projeto Atual' para validar fisicamente no ISC.", 10, "#A9C4D9");
        box.AddChild(_challengeEvalLbl);
    }

    private void BuildInspectorTab()
    {
        ScrollContainer scroll = new() { Name = "Inspetor", SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        _rightTabs.AddChild(scroll);

        VBoxContainer box = new() { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        box.AddThemeConstantOverride("separation", 5);
        scroll.AddChild(box);

        _inspCatalogLbl = MakeLabel("Nenhum equipamento selecionado.", 10, "#C7D5E2");
        box.AddChild(_inspCatalogLbl);

        box.AddChild(new HSeparator());
        box.AddChild(MakeLabel("[INSTALAÇÃO & OPERAÇÃO — EDITÁVEL]", 10, "#E5C67B"));

        HBoxContainer rName = new();
        rName.AddChild(MakeLabel("Tag/Nome:", 10, "#B4C4D2", wrap: false));
        _editName = new LineEdit { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _editName.AddThemeFontSizeOverride("font_size", 10);
        rName.AddChild(_editName);
        box.AddChild(rName);

        HBoxContainer rGeom = new();
        rGeom.AddChild(MakeLabel("Elev(m):", 10, "#B4C4D2", wrap: false));
        _editElev = new SpinBox { MinValue = 0.0, MaxValue = 25.0, Step = 0.5, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rGeom.AddChild(_editElev);
        rGeom.AddChild(MakeLabel("Yaw(°):", 10, "#B4C4D2", wrap: false));
        _editYaw = new SpinBox { MinValue = -360.0, MaxValue = 360.0, Step = 15.0, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        rGeom.AddChild(_editYaw);
        box.AddChild(rGeom);

        _editPrimaryLbl = MakeLabel("Parâmetro:", 10, "#B4C4D2");
        _editPrimaryVal = new SpinBox { MinValue = 0.0, MaxValue = 200.0, Step = 1.0 };
        box.AddChild(_editPrimaryLbl);
        box.AddChild(_editPrimaryVal);

        _editPumpRun = new CheckButton { Text = "Bomba Ligada (Running)", Visible = false };
        _editPumpPower = new CheckButton { Text = "Energia 400V Ativa (Power)", Visible = false };
        _editPumpRun.AddThemeFontSizeOverride("font_size", 10);
        _editPumpPower.AddThemeFontSizeOverride("font_size", 10);
        box.AddChild(_editPumpRun);
        box.AddChild(_editPumpPower);

        _btnApplyEdit = MakeBtn("Aplicar Alterações (Transacional)", OnApplyEditClicked);
        box.AddChild(_btnApplyEdit);

        box.AddChild(new HSeparator());
        box.AddChild(MakeLabel("[RESULTADOS CALCULADOS — ISC]", 10, "#6EB5D9"));
        _inspCalcLbl = MakeLabel("", 10, "#D6E6F2");
        box.AddChild(_inspCalcLbl);

        // Live Test Controls (visible in M3 Test Mode)
        _testControlsBox = new VBoxContainer { Visible = false };
        _testControlsBox.AddThemeConstantOverride("separation", 4);
        box.AddChild(_testControlsBox);

        _testControlsBox.AddChild(new HSeparator());
        _testControlsBox.AddChild(MakeLabel("CONTROLES DO MODO DE TESTE (ISC)", 10, "#E5C67B"));

        HBoxContainer playRow = new();
        _btnTestPlayPause = MakeBtn("❚❚ Pausar", () => TestPausedToggled?.Invoke(!_testPaused));
        _btnTestStep = MakeBtn("+1 Tick", () => TestSingleStepRequested?.Invoke());
        _btnTestReset = MakeBtn("Reiniciar", () => TestResetRequested?.Invoke());
        playRow.AddChild(_btnTestPlayPause);
        playRow.AddChild(_btnTestStep);
        playRow.AddChild(_btnTestReset);
        _testControlsBox.AddChild(playRow);

        HBoxContainer spdRow = new();
        spdRow.AddChild(MakeBtn("1×", () => TestSpeedSelected?.Invoke(1.0)));
        spdRow.AddChild(MakeBtn("2×", () => TestSpeedSelected?.Invoke(2.0)));
        spdRow.AddChild(MakeBtn("5×", () => TestSpeedSelected?.Invoke(5.0)));
        _btnTestSaveExec = MakeBtn("Salv. Exec", () => TestSaveExecutionRequested?.Invoke());
        _btnTestLoadExec = MakeBtn("Carr. Exec", () => TestLoadExecutionRequested?.Invoke());
        spdRow.AddChild(_btnTestSaveExec);
        spdRow.AddChild(_btnTestLoadExec);
        _testControlsBox.AddChild(spdRow);

        HBoxContainer ovRow = new();
        string[] ovNames = ["AIR", "Vazão", "Press.", "Nível", "Energ."];
        _overlayBtns = new Button[ovNames.Length];
        for (int i = 0; i < ovNames.Length; i++)
        {
            HydraulicVisualOverlayMode m = (HydraulicVisualOverlayMode)i;
            _overlayBtns[i] = MakeBtn(ovNames[i], () => DataOverlaySelected?.Invoke(m));
            ovRow.AddChild(_overlayBtns[i]);
        }
        _testControlsBox.AddChild(ovRow);

        _testSolverSummaryLbl = MakeLabel("", 10, "#B8D0E0");
        _testControlsBox.AddChild(_testSolverSummaryLbl);
    }

    private void BuildFlowsheetTab()
    {
        VBoxContainer box = new() { Name = "Fluxo 2D" };
        box.AddThemeConstantOverride("separation", 4);
        _rightTabs.AddChild(box);

        box.AddChild(MakeLabel("Fluxograma 2D derivado do projeto • Clique: focar 3D • Arraste: organizar 2D (3D intacto)", 9, "#A3B8C9"));
        _flowsheet = new FlowsheetCanvasControl();
        _flowsheet.NodeSelected += id => FocusEquipmentRequested?.Invoke(id);
        _flowsheet.NodePositionCommitted += (id, pos) => FlowsheetNodeMoved?.Invoke(id, pos);
        box.AddChild(_flowsheet);
    }

    private void BuildBomTab()
    {
        VBoxContainer box = new() { Name = "BOM" };
        box.AddThemeConstantOverride("separation", 5);
        _rightTabs.AddChild(box);

        _bomSummaryLbl = MakeLabel("", 10, "#E5C67B");
        box.AddChild(_bomSummaryLbl);

        _bomTableLbl = new RichTextLabel
        {
            SizeFlagsVertical = Control.SizeFlags.ExpandFill,
            ScrollActive = true,
            SelectionEnabled = true
        };
        _bomTableLbl.AddThemeFontSizeOverride("normal_font_size", 10);
        _bomTableLbl.AddThemeColorOverride("default_color", new Color("#D4DFE8"));
        box.AddChild(_bomTableLbl);

        _btnExportBom = MakeBtn("Exportar BOM (.csv)", () => ExportBomCsvRequested?.Invoke());
        box.AddChild(_btnExportBom);
    }

    private void BuildAssistantTab()
    {
        VBoxContainer box = new() { Name = "Assistente" };
        box.AddThemeConstantOverride("separation", 5);
        _rightTabs.AddChild(box);

        _assistSummaryLbl = MakeLabel("", 10, "#E5C67B");
        box.AddChild(_assistSummaryLbl);

        ScrollContainer sc = new() { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        box.AddChild(sc);

        _assistListBox = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        _assistListBox.AddThemeConstantOverride("separation", 4);
        sc.AddChild(_assistListBox);
    }
}
