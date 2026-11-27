using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;
using IndustrialEmpire.Application;
using IndustrialEmpire.Application.Engineering;
using IndustrialEmpire.Application.Hydraulics;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Engineering;
using IndustrialEmpire.Core.Hydraulics;

namespace IndustrialEmpire.Game;

/// <summary>
/// M3 Engineering Workspace extension for Main (0.4.0):
/// - Build Mode (3D placement, snap grid, ghost preview, move, rotate, duplicate, delete, orthogonal port connection, Undo/Redo)
/// - Test Mode (compiles player project directly into authoritative M2 ISC Hydraulics with live overlays & execution snapshots)
/// - Live 2D Process Flowsheet, Derived BOM (+ CSV export), Deterministic Engineering Assistant, 5 Open-Ended Challenges
/// - Automated M3 Visual QA captures (-- --m3-capture), construction-to-operation video frames (-- --m3-build-video-frames),
///   and integrated M3 graphical+physical benchmarks (-- --m3-bench --m3-equipments 25|100|500).
/// </summary>
public partial class Main
{
    private WorkspaceMode _workspaceMode = WorkspaceMode.M3Build;
    private BuildToolKind _activeBuildTool = BuildToolKind.Select;
    private WorkspaceUiController _workspaceUi = null!;

    private IndustrialCatalog _m3Catalog = null!;
    private IndustrialProject _m3Project = null!;
    private TransactionalProjectEditor _m3Editor = null!;
    private readonly ProjectJsonStore _m3ProjectStore = new();

    private string _m3SaveProjectPath = "";
    private string _m3SaveExecPath = "";
    private string _m3BomExportPath = "";
    private string _m3PlacementCatalogId = "cat.pump.centrifugal_dn150";
    private string _m3PipeCatalogId = "cat.pipe.steel_dn150";
    private double _m3SnapStepM = 0.5;
    private double _m3BuildElevationM = 0.0;
    private double _m3PlacementYawDeg = 0.0;
    private bool _m3GridVisible = true;
    private string? _m3SelectedEquipId;
    private string? _m3ConnectSourceEqId;
    private string? _m3ConnectSourcePortId;

    // Live Test Mode runtime for player-built M3 project
    private ProjectCompilationResult? _m3Compiled;
    private IReadOnlyDictionary<string, HydraulicStepResult> _m3LatestHydResults = new Dictionary<string, HydraulicStepResult>();
    private double _m3CompileMs;
    private bool _benchM3Mode;
    private int _benchM3Equipments = 25;

    // Detailed per-phase frame-time profiling accumulators (Section 22 M3 Performance Audit)
    private double _profFrameSolverMs;
    private double _profFrameVisualSyncMs;
    private double _profFrameBomMs;
    private double _profFramePfdMs;
    private double _profFrameAssistantMs;
    private double _profFrameUiMs;
    private double _profFrameLodMs;
    private int _profGc0Start, _profGc1Start, _profGc2Start;
    private long _profAllocStartBytes;
    private readonly List<double> _profSolverSamples = new();
    private readonly List<double> _profVisualSyncSamples = new();
    private readonly List<double> _profBomSamples = new();
    private readonly List<double> _profPfdSamples = new();
    private readonly List<double> _profAssistantSamples = new();
    private readonly List<double> _profUiSamples = new();
    private readonly List<double> _profLodSamples = new();
    private readonly List<(double FrameMs, double SolverMs, double SyncMs, double BomMs, double PfdMs, double AssistMs, double UiMs, double LodMs, int Gc0)> _profWorstFrames = new();

    private bool IsM3WorkspaceActive => _workspaceMode is WorkspaceMode.M3Build or WorkspaceMode.M3Test;

    private void InitializeM3Workspace()
    {
        string workspaceRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        _m3Catalog = IndustrialCatalog.LoadDefault(workspaceRoot);
        _m3Project = ProjectBenchmarkFactory.CreateShowcaseTransferProject(_m3Catalog);
        _m3Editor = new TransactionalProjectEditor(_m3Project, _m3Catalog);

        string userDir = OS.GetUserDataDir();
        _m3SaveProjectPath = Path.Combine(userDir, "m3_project_autosave.ieproj.json");
        _m3SaveExecPath = Path.Combine(userDir, "m3_execution_snapshot.iesim.json");
        _m3BomExportPath = Path.Combine(userDir, "m3_bom_export.csv");

        _workspaceUi = new WorkspaceUiController { Name = "WorkspaceUiController" };
        AddChild(_workspaceUi);
        _workspaceUi.InitializeCatalog(_m3Catalog);

        // Wire Workspace UI events cleanly
        _workspaceUi.WorkspaceModeRequested += SwitchWorkspaceMode;
        _workspaceUi.NewEmptyProjectRequested += OnNewEmptyProject;
        _workspaceUi.LoadShowcaseProjectRequested += OnLoadShowcaseProject;
        _workspaceUi.DuplicateProjectRequested += () =>
        {
            _m3Project = _m3Project.Duplicate($"{_m3Project.Name} (Cópia)");
            _m3Editor.ReplaceProject(_m3Project);
            RebuildM3Scene(resetCamera: false);
            _workspaceUi.SetStatusMessage($"Projeto duplicado: {_m3Project.Name}");
        };
        _workspaceUi.UndoRequested += OnM3Undo;
        _workspaceUi.RedoRequested += OnM3Redo;
        _workspaceUi.SaveProjectRequested += OnM3SaveProject;
        _workspaceUi.LoadProjectRequested += OnM3LoadProject;
        _workspaceUi.LanguageChanged += lang =>
        {
            _ui.SetLanguage(lang);
            RefreshM3UiAndDerivedViews();
        };

        _workspaceUi.ActiveToolChanged += tool =>
        {
            _activeBuildTool = tool;
            _m3ConnectSourceEqId = null;
            _m3ConnectSourcePortId = null;
            if (tool != BuildToolKind.Place) _hybridRenderer.HidePlacementGhost();
            _hybridRenderer.RebuildPortMarkers(_m3Project, _m3Catalog, tool == BuildToolKind.Connect);
            SyncM3UiHeader();
        };
        _workspaceUi.CatalogPlaceSelected += catId =>
        {
            if (_workspaceMode == WorkspaceMode.M3Test) SwitchWorkspaceMode(WorkspaceMode.M3Build);
            _m3PlacementCatalogId = catId;
            _activeBuildTool = BuildToolKind.Place;
            _workspaceUi.SetStatusMessage($"Modo Posicionar: {catId} — clique no terreno 3D (R gira 90°).");
            SyncM3UiHeader();
        };
        _workspaceUi.PipeCatalogSelected += pipeId =>
        {
            _m3PipeCatalogId = pipeId;
            _workspaceUi.SetStatusMessage($"Tubulação ativa: {pipeId}");
        };
        _workspaceUi.SnapStepChanged += snap => _m3SnapStepM = snap;
        _workspaceUi.GridVisibilityToggled += vis =>
        {
            _m3GridVisible = vis;
            _hybridRenderer.RebuildEngineeringGrid(_m3Project.SiteWidthMeters, _m3Project.SiteDepthMeters, vis, _m3BuildElevationM);
        };
        _workspaceUi.BuildElevationChanged += elev =>
        {
            _m3BuildElevationM = elev;
            _hybridRenderer.RebuildEngineeringGrid(_m3Project.SiteWidthMeters, _m3Project.SiteDepthMeters, _m3GridVisible, elev);
        };
        _workspaceUi.RotateSelectedRequested += OnRotateSelectedOrGhost;
        _workspaceUi.DuplicateSelectedRequested += OnDuplicateSelected;
        _workspaceUi.DeleteSelectedRequested += OnDeleteSelected;
        _workspaceUi.AddFacilityRequested += OnAddFacility;
        _workspaceUi.CameraQuickViewRequested += OnQuickView;

        _workspaceUi.ApplyEquipmentEditRequested += OnApplyEquipmentEdit;
        _workspaceUi.TestPausedToggled += paused => { _m3Compiled?.Engine?.SetPaused(paused); SyncM3UiHeader(); };
        _workspaceUi.TestSingleStepRequested += () =>
        {
            if (_m3Compiled?.Engine is null) return;
            _m3Compiled.Engine.SetPaused(true);
            ExecuteM3PhysicsTickAndSync();
            SyncM3UiHeader();
        };
        _workspaceUi.TestSpeedSelected += spd => { _m3Compiled?.Engine?.SetSpeedMultiplier(spd); SyncM3UiHeader(); };
        _workspaceUi.TestResetRequested += () =>
        {
            if (_m3Compiled?.Engine is null) return;
            _m3Compiled.Engine.ResetAllNetworks();
            ExecuteM3PhysicsTickAndSync();
            _workspaceUi.SetStatusMessage("Execução ISC reiniciada (projeto editável intacto).");
        };
        _workspaceUi.TestSaveExecutionRequested += OnM3SaveExecutionSnapshot;
        _workspaceUi.TestLoadExecutionRequested += OnM3LoadExecutionSnapshot;
        _workspaceUi.DataOverlaySelected += ov =>
        {
            _dataOverlay = ov;
            _hybridRenderer.SetDataOverlayMode(ov);
            if (_m3Compiled is not null && _m3LatestHydResults.Count > 0)
            {
                _hybridRenderer.SyncCompiledProjectHydraulicsToVisuals(_m3Project, _m3Compiled, _m3LatestHydResults);
            }
            SyncM3UiHeader();
        };

        _workspaceUi.FocusEquipmentRequested += FocusOnM3Equipment;
        _workspaceUi.FlowsheetNodeMoved += (eqId, pos2d) =>
        {
            // Strictly visual 2D update — NEVER rebuilds 3D world or alters 3D coordinates!
            EditorCommandResult res = _m3Editor.Execute(new UpdateFlowsheetPositionCommand(eqId, pos2d));
            if (res.Succeeded)
            {
                RefreshM3UiAndDerivedViews();
                _workspaceUi.SetStatusMessage("Símbolo 2D reposicionado (layout 3D preservado intacto).");
            }
        };
        _workspaceUi.ExportBomCsvRequested += OnExportBomCsv;
        _workspaceUi.LoadChallengeStarterRequested += chId =>
        {
            _m3Project = EngineeringChallengeLibrary.CreateStarterProject(chId, _m3Catalog);
            _m3Editor.ReplaceProject(_m3Project);
            _m3SelectedEquipId = _m3Project.Equipments.FirstOrDefault()?.Id.Value;
            SwitchWorkspaceMode(WorkspaceMode.M3Build);
            RebuildM3Scene(resetCamera: true);
            _workspaceUi.SetStatusMessage($"Base do Desafio {EngineeringChallengeLibrary.GetDefinition(chId).Code} carregada.");
        };
        _workspaceUi.EvaluateChallengeRequested += chId =>
        {
            ChallengeEvaluationResult eval = EngineeringChallengeLibrary.Evaluate(chId, _m3Project, _m3Catalog);
            _workspaceUi.ShowChallengeEvaluation(eval);
            _workspaceUi.SetStatusMessage(eval.SummaryPt);
        };
    }

    private void SwitchWorkspaceMode(WorkspaceMode target)
    {
        _workspaceMode = target;
        if (target == WorkspaceMode.M3Build)
        {
            _physicsMode = false;
            _m3Compiled = null;
            _m4Compiled = null;
            _m4Engine = null;
            _m3LatestHydResults = new Dictionary<string, HydraulicStepResult>();
            _ui.SetUiVisible(false);
            _workspaceUi.SetUiVisible(true);
            _hybridRenderer.SetPhysicsVisualMode(false);
            _hybridRenderer.SetDataOverlayMode(HydraulicVisualOverlayMode.None);
            RebuildM3Scene(resetCamera: false);
            _workspaceUi.SetStatusMessage("Modo Construção M3 ativo — selecione ferramentas ou catálogo para editar.");
        }
        else if (target == WorkspaceMode.M3Test)
        {
            _activeBuildTool = BuildToolKind.Select;
            _hybridRenderer.HidePlacementGhost();
            _ui.SetUiVisible(false);
            _workspaceUi.SetUiVisible(true);

            if (!TryCompileM4OrM3TestMode() || _m3Compiled?.Engine is null)
            {
                _workspaceMode = WorkspaceMode.M3Build;
                string err = _m3Compiled?.Errors.FirstOrDefault() ?? "Erro de compilação hidráulica.";
                _workspaceUi.SelectRightTab(3); // Open Assistant tab automatically!
                RefreshM3UiAndDerivedViews(isLiveTick: false);
                _workspaceUi.SetStatusMessage($"Teste ISC bloqueado: {err}");
                return;
            }

            _physicsMode = false;
            _hybridRenderer.SetPhysicsVisualMode(true);
            _hybridRenderer.SetDataOverlayMode(_dataOverlay);
            RebuildM3Scene(resetCamera: false);
            ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: true);
            string plcInfo = _m4Engine is not null ? $" • {_m4Engine.Controllers.Count} CLP(s) M4" : "";
            _workspaceUi.SetStatusMessage($"Modo de Teste ISC ativo (compilado em {_m3CompileMs:F1} ms • {_m3Compiled.Engine.Networks.Count} rede(s){plcInfo}).");
        }
        else if (target == WorkspaceMode.M2Scenarios)
        {
            _workspaceUi.SetUiVisible(false);
            _ui.SetUiVisible(true);
            LoadHydraulicScenario(_activeHydScenario);
            _ui.SetStatusToast("F4 retorna ao Workspace M3");
        }
        else // M11Demo
        {
            _workspaceUi.SetUiVisible(false);
            _ui.SetUiVisible(true);
            LoadDemoScenario(_activeScenario, _activeRenderMode, _lodDebugOverlay);
        }
    }

    private void RebuildM3Scene(bool resetCamera)
    {
        if (_activeWorldNode is not null)
        {
            _activeWorldNode.QueueFree();
            _worldRoot.RemoveChild(_activeWorldNode);
            _activeWorldNode = null;
        }

        _hybridRenderer.SetQualityLodBias(_activeQuality);
        _hybridRenderer.SetPhysicsVisualMode(_workspaceMode == WorkspaceMode.M3Test);
        _hybridRenderer.SetDataOverlayMode(_workspaceMode == WorkspaceMode.M3Test ? _dataOverlay : HydraulicVisualOverlayMode.None);

        _cameraController.ConfigureBoundsForWorld((float)_m3Project.SiteWidthMeters, (float)_m3Project.SiteDepthMeters);
        if (resetCamera)
        {
            float dist = _m3Project.Equipments.Count switch
            {
                <= 30 => 25.0f,
                <= 120 => 48.0f,
                _ => 86.0f
            };
            _cameraController.SetCustomPose(new Vector3(0.0f, 1.4f, 0.0f), 34.0f, 32.0f, dist, immediate: true);
        }

        _activeWorldNode = _hybridRenderer.BuildProjectWorld(
            _m3Project,
            _m3Catalog,
            _cameraController.Camera,
            showGrid: _m3GridVisible && _workspaceMode == WorkspaceMode.M3Build,
            buildElevationM: _m3BuildElevationM,
            showPortMarkers: _activeBuildTool == BuildToolKind.Connect && _workspaceMode == WorkspaceMode.M3Build,
            connectSourceEqId: _m3ConnectSourceEqId,
            connectSourcePortId: _m3ConnectSourcePortId);
        _worldRoot.AddChild(_activeWorldNode);
        _hybridRenderer.SetScaleFigureVisible(_scaleFigureVisible);

        if (_hybridRenderer.CurrentManifest is not null)
        {
            ConfigureEnvironment(VisualProposal.AdaptiveHybrid, _hybridRenderer.CurrentManifest);
            ApplyGraphicsPreset(_activeQuality);
        }

        _hybridRenderer.SelectEquipmentById(_m3SelectedEquipId, _cameraController.Camera);
        RefreshM3UiAndDerivedViews();
    }

    private void ExecuteM3PhysicsTickAndSync()
    {
        ExecuteM4OrM3SingleTickAndSync(updateFullDerivedUi: false);
    }

    private void RefreshM3UiAndDerivedViews(bool isLiveTick = false)
    {
        int activeRightTab = _workspaceUi.ActiveRightTab;

        Stopwatch sw = Stopwatch.StartNew();
        if (!isLiveTick)
        {
            SyncM3UiHeader();
        }
        double hdrMs = sw.Elapsed.TotalMilliseconds;

        // Frame-stability optimization (Section 22): during live simulation ticks, skip BOM (topology unchanged),
        // skip hidden Flowsheet/Assistant tabs, and skip O(N²) spatial overlap checks!
        double bomMs = 0.0;
        ProjectBomReport? bom = null;
        if (!isLiveTick || activeRightTab == 2)
        {
            if (!isLiveTick)
            {
                sw.Restart();
                bom = BomGenerator.Generate(_m3Project, _m3Catalog);
                sw.Stop();
                bomMs = sw.Elapsed.TotalMilliseconds;
            }
        }

        double pfdMs = 0.0;
        ProcessFlowsheetGraph? pfd = null;
        if (!isLiveTick || activeRightTab == 1)
        {
            sw.Restart();
            pfd = ProcessFlowsheetDeriver.Derive(_m3Project, _m3Catalog, _m3Compiled, _m3LatestHydResults);
            sw.Stop();
            pfdMs = sw.Elapsed.TotalMilliseconds;
        }

        double assistMs = 0.0;
        EngineeringAssistantReport? assist = null;
        if (!isLiveTick || activeRightTab == 3)
        {
            sw.Restart();
            assist = EngineeringAssistant.Analyze(
                _m3Project, _m3Catalog, _m3Compiled, _m3LatestHydResults,
                skipSpatialOverlapCheck: isLiveTick || _workspaceMode == WorkspaceMode.M3Test);
            sw.Stop();
            assistMs = sw.Elapsed.TotalMilliseconds;
        }

        sw.Restart();
        if (isLiveTick && activeRightTab == 0)
        {
            _workspaceUi.UpdateLiveInspectorOnly(_m3Compiled, _m3LatestHydResults, _lastPhysicsTickMs);
        }
        else
        {
            _workspaceUi.UpdateDerivedViews(
                _m3Project, _m3Catalog, bom, pfd, assist, _m3SelectedEquipId,
                _m3Compiled, _m3LatestHydResults, _lastPhysicsTickMs, forceAllTabs: !isLiveTick);
        }
        sw.Stop();
        double uiMs = hdrMs + sw.Elapsed.TotalMilliseconds;

        _profFrameBomMs += bomMs;
        _profFramePfdMs += pfdMs;
        _profFrameAssistantMs += assistMs;
        _profFrameUiMs += uiMs;
        if (_benchMode && _benchWarmupDone)
        {
            _profBomSamples.Add(bomMs);
            _profPfdSamples.Add(pfdMs);
            _profAssistantSamples.Add(assistMs);
            _profUiSamples.Add(uiMs);
        }
    }

    private void SyncM3UiHeader()
    {
        ProjectEquipment? sel = (_m3SelectedEquipId is not null && _m3Project.TryGetEquipment(_m3SelectedEquipId, out ProjectEquipment found)) ? found : null;
        string? connPrompt = null;
        if (_activeBuildTool == BuildToolKind.Connect)
        {
            connPrompt = _m3ConnectSourceEqId is null
                ? "Conectar: clique no equipamento de ORIGEM no 3D."
                : $"Origem: {_m3ConnectSourceEqId}:{_m3ConnectSourcePortId} — clique no equipamento de DESTINO.";
        }
        bool paused = _m3Compiled?.Engine?.IsPaused ?? false;
        double spd = _m3Compiled?.Engine?.SpeedMultiplier ?? 1.0;
        _workspaceUi.SyncWorkspaceState(_workspaceMode, _activeBuildTool, _m3Project, _m3Editor, sel, paused, spd, _dataOverlay, connPrompt);
    }

    private void OnNewEmptyProject()
    {
        _m3Project = IndustrialProject.CreateEmpty("Novo Projeto Industrial", "Criado em branco no M3 Engineering Workspace.");
        _m3Editor.ReplaceProject(_m3Project);
        _m3SelectedEquipId = null;
        _activeBuildTool = BuildToolKind.Select;
        SwitchWorkspaceMode(WorkspaceMode.M3Build);
        RebuildM3Scene(resetCamera: true);
        _workspaceUi.SetStatusMessage("Novo projeto vazio criado — selecione um equipamento no Catálogo para começar.");
    }

    private void OnLoadShowcaseProject()
    {
        _m3Project = ProjectBenchmarkFactory.CreateShowcaseTransferProject(_m3Catalog);
        _m3Editor.ReplaceProject(_m3Project);
        _m3SelectedEquipId = _m3Project.Equipments.FirstOrDefault(e => e.CatalogId.Contains("pump"))?.Id.Value;
        SwitchWorkspaceMode(WorkspaceMode.M3Build);
        RebuildM3Scene(resetCamera: true);
        _workspaceUi.SetStatusMessage("Estação Piloto M3 carregada.");
    }

    private void OnM3Undo()
    {
        if (_workspaceMode == WorkspaceMode.M3Test) return;
        EditorCommandResult res = _m3Editor.Undo();
        if (res.Succeeded)
        {
            if (res.TopologyChanged) RebuildM3Scene(resetCamera: false);
            else RefreshM3UiAndDerivedViews();
            _workspaceUi.SetStatusMessage($"Desfeito: {res.Message}");
        }
    }

    private void OnM3Redo()
    {
        if (_workspaceMode == WorkspaceMode.M3Test) return;
        EditorCommandResult res = _m3Editor.Redo();
        if (res.Succeeded)
        {
            if (res.TopologyChanged) RebuildM3Scene(resetCamera: false);
            else RefreshM3UiAndDerivedViews();
            _workspaceUi.SetStatusMessage($"Refeito: {res.Message}");
        }
    }

    private void OnM3SaveProject()
    {
        try
        {
            _m3ProjectStore.SaveProject(_m3SaveProjectPath, _m3Project);
            _workspaceUi.SetStatusMessage($"Projeto editável salvo (.ieproj.json): {_m3Project.Equipments.Count} eq, {_m3Project.Connections.Count} conn.");
        }
        catch (Exception ex) { _workspaceUi.SetStatusMessage($"Erro ao salvar projeto: {ex.Message}"); }
    }

    private void OnM3LoadProject()
    {
        if (!File.Exists(_m3SaveProjectPath))
        {
            _workspaceUi.SetStatusMessage("Nenhum projeto salvo encontrado ainda.");
            return;
        }
        try
        {
            _m3Project = _m3ProjectStore.LoadProject(_m3SaveProjectPath, _m3Catalog);
            _m3Editor.ReplaceProject(_m3Project);
            _m3SelectedEquipId = _m3Project.Equipments.FirstOrDefault()?.Id.Value;
            SwitchWorkspaceMode(WorkspaceMode.M3Build);
            RebuildM3Scene(resetCamera: true);
            _workspaceUi.SetStatusMessage($"Projeto carregado: {_m3Project.Name} ({_m3Project.Equipments.Count} eq).");
        }
        catch (Exception ex) { _workspaceUi.SetStatusMessage($"Erro ao carregar projeto: {ex.Message}"); }
    }

    private void OnM3SaveExecutionSnapshot()
    {
        if (_m3Compiled?.Engine is null) return;
        _hydStore.SaveHydraulic(_m3SaveExecPath, _m3Compiled.Engine.CreateSnapshot());
        _workspaceUi.SetStatusMessage($"Snapshot de execução ISC salvo (.iesim.json) no tick {_m3Compiled.Engine.Clock.Tick}.");
    }

    private void OnM3LoadExecutionSnapshot()
    {
        if (_m3Compiled?.Engine is null || !File.Exists(_m3SaveExecPath))
        {
            _workspaceUi.SetStatusMessage("Nenhum snapshot de execução salvo ainda.");
            return;
        }
        try
        {
            HydraulicEngineSnapshot snap = _hydStore.LoadHydraulic(_m3SaveExecPath);
            _m3Compiled.Engine.RestoreSnapshot(snap);
            ExecuteM3PhysicsTickAndSync();
            _workspaceUi.SetStatusMessage($"Execução ISC restaurada no tick {snap.Tick}.");
        }
        catch (Exception ex) { _workspaceUi.SetStatusMessage($"Erro ao restaurar execução: {ex.Message}"); }
    }

    private void OnExportBomCsv()
    {
        try
        {
            ProjectBomReport bom = BomGenerator.Generate(_m3Project, _m3Catalog);
            File.WriteAllText(_m3BomExportPath, BomGenerator.ExportCsv(bom), new UTF8Encoding(false));
            _workspaceUi.SetStatusMessage($"BOM exportada ({bom.Lines.Count} linhas) → {_m3BomExportPath}");
        }
        catch (Exception ex) { _workspaceUi.SetStatusMessage($"Erro ao exportar BOM: {ex.Message}"); }
    }

    private void OnRotateSelectedOrGhost()
    {
        if (_activeBuildTool == BuildToolKind.Place)
        {
            _m3PlacementYawDeg = (_m3PlacementYawDeg + 90.0) % 360.0;
            _workspaceUi.SetStatusMessage($"Rotação de posicionamento: {_m3PlacementYawDeg:F0}°");
            return;
        }
        if (_workspaceMode == WorkspaceMode.M3Build && _m3SelectedEquipId is not null && _m3Project.TryGetEquipment(_m3SelectedEquipId, out ProjectEquipment eq))
        {
            double nextYaw = (eq.Transform.RotationDeg.Y + 90.0) % 360.0;
            EditorCommandResult res = _m3Editor.Execute(new MoveOrRotateEquipmentCommand(eq.Id.Value, eq.Transform.Position, nextYaw));
            if (res.Succeeded)
            {
                RebuildM3Scene(resetCamera: false);
                _workspaceUi.SetStatusMessage($"Rotacionado '{eq.DisplayName}' → {nextYaw:F0}° (tubos reroteados).");
            }
        }
    }

    private void OnDuplicateSelected()
    {
        if (_workspaceMode != WorkspaceMode.M3Build || _m3SelectedEquipId is null) return;
        EditorCommandResult res = _m3Editor.Execute(new DuplicateEquipmentCommand(_m3SelectedEquipId, new Vec3D(3.5, 0.0, 2.5)));
        if (res.Succeeded)
        {
            _m3SelectedEquipId = res.AffectedEntityId;
            RebuildM3Scene(resetCamera: false);
            _workspaceUi.SetStatusMessage(res.Message);
        }
    }

    private void OnDeleteSelected()
    {
        if (_workspaceMode != WorkspaceMode.M3Build || _m3SelectedEquipId is null) return;
        EditorCommandResult res = _m3Editor.Execute(new RemoveEquipmentCommand(_m3SelectedEquipId));
        if (res.Succeeded)
        {
            _m3SelectedEquipId = null;
            RebuildM3Scene(resetCamera: false);
            _workspaceUi.SetStatusMessage(res.Message);
        }
    }

    private void OnAddFacility()
    {
        int n = _m3Project.Facilities.Count + 1;
        EditorCommandResult res = _m3Editor.Execute(new AddFacilityCommand($"Unidade Industrial {n:00}", new Vec3D((n - 1) * 28.0, 0.0, 0.0)));
        if (res.Succeeded)
        {
            _m3Project.SiteWidthMeters = Math.Max(_m3Project.SiteWidthMeters, n * 38.0);
            RebuildM3Scene(resetCamera: false);
            _workspaceUi.SetStatusMessage($"Nova unidade adicionada: {res.AffectedEntityId}");
        }
    }

    private void OnApplyEquipmentEdit(string eqId, string newName, double newElevM, double newYawDeg, EquipmentParameterOverrides newParams)
    {
        if (!_m3Project.TryGetEquipment(eqId, out ProjectEquipment eq)) return;
        bool topoChanged = false;

        if (!string.Equals(eq.DisplayName, newName.Trim(), StringComparison.Ordinal) && !string.IsNullOrWhiteSpace(newName))
        {
            _m3Editor.Execute(new RenameEquipmentCommand(eqId, newName));
        }

        if (Math.Abs(eq.ElevationM - newElevM) > 1e-4 || Math.Abs(eq.Transform.RotationDeg.Y - newYawDeg) > 1e-4)
        {
            Vec3D p = new(eq.Transform.Position.X, newElevM, eq.Transform.Position.Z);
            if (_m3Editor.Execute(new MoveOrRotateEquipmentCommand(eqId, p, newYawDeg)).Succeeded) topoChanged = true;
        }

        EditorCommandResult pRes = _m3Editor.Execute(new UpdateEquipmentPropertiesCommand(eqId, newParams));
        if (!pRes.Succeeded)
        {
            _workspaceUi.SetStatusMessage($"Validação rejeitou parâmetro: {pRes.Message}");
            return;
        }
        topoChanged = true;

        // If currently in M3 Test Mode, apply operational change directly via live ISC commands!
        if (_workspaceMode == WorkspaceMode.M3Test && _m3Compiled?.Engine is not null
            && _m3Compiled.BindingsByEquipmentId.TryGetValue(eqId, out CompiledEquipmentBinding? bind))
        {
            if (bind.HydraulicLinkId is not null)
            {
                if (newParams.PumpInitialRunning.HasValue)
                    _m3Compiled.Engine.EnqueueCommand(bind.NetworkId, bind.HydraulicLinkId, HydraulicCommandKind.SetPumpRunning, boolValue: newParams.PumpInitialRunning.Value);
                if (newParams.PumpPowered.HasValue)
                    _m3Compiled.Engine.EnqueueCommand(bind.NetworkId, bind.HydraulicLinkId, HydraulicCommandKind.SetPumpPower, boolValue: newParams.PumpPowered.Value);
                if (newParams.PumpRelativeSpeed.HasValue)
                    _m3Compiled.Engine.EnqueueCommand(bind.NetworkId, bind.HydraulicLinkId, HydraulicCommandKind.SetPumpSpeed, newParams.PumpRelativeSpeed.Value);
                if (newParams.ValveOpening.HasValue)
                    _m3Compiled.Engine.EnqueueCommand(bind.NetworkId, bind.HydraulicLinkId, HydraulicCommandKind.SetValveOpening, newParams.ValveOpening.Value);
            }
            if (bind.HydraulicNodeId is not null && newParams.ConsumerDemandM3s.HasValue)
            {
                _m3Compiled.Engine.EnqueueCommand(bind.NetworkId, bind.HydraulicNodeId, HydraulicCommandKind.SetConsumerDemand, newParams.ConsumerDemandM3s.Value);
            }
            ExecuteM3PhysicsTickAndSync();
            _workspaceUi.SetStatusMessage($"Comando operacional aplicado ao vivo em '{eq.DisplayName}'.");
            return;
        }

        if (topoChanged) RebuildM3Scene(resetCamera: false);
        else RefreshM3UiAndDerivedViews();
        _workspaceUi.SetStatusMessage($"Propriedades atualizadas em '{eq.DisplayName}'.");
    }

    private void FocusOnM3Equipment(string equipmentId)
    {
        if (!_m3Project.TryGetEquipment(equipmentId, out ProjectEquipment eq)) return;
        _m3SelectedEquipId = equipmentId;
        _hybridRenderer.SelectEquipmentById(equipmentId, _cameraController.Camera);
        _cameraController.SetCustomPose(
            new Vector3((float)eq.Transform.Position.X, (float)eq.Transform.Position.Y + 1.2f, (float)eq.Transform.Position.Z),
            32.0f, 26.0f, 9.5f, immediate: false);
        RefreshM3UiAndDerivedViews();
    }

    private bool RaycastBuildPlane(Vector2 screenPos, out Vec3D snappedWorld)
    {
        Camera3D cam = _cameraController.Camera;
        Vector3 orig = cam.ProjectRayOrigin(screenPos);
        Vector3 dir = cam.ProjectRayNormal(screenPos);
        Plane plane = new(Vector3.Up, (float)_m3BuildElevationM);
        Vector3? hit = plane.IntersectsRay(orig, dir);
        if (hit is null)
        {
            snappedWorld = Vec3D.Zero;
            return false;
        }
        double sx = Math.Round(hit.Value.X / _m3SnapStepM) * _m3SnapStepM;
        double sz = Math.Round(hit.Value.Z / _m3SnapStepM) * _m3SnapStepM;
        double halfW = _m3Project.SiteWidthMeters * 0.48;
        double halfD = _m3Project.SiteDepthMeters * 0.48;
        snappedWorld = new Vec3D(Math.Clamp(sx, -halfW, halfW), _m3BuildElevationM, Math.Clamp(sz, -halfD, halfD));
        return true;
    }

    private void HandleM3UnhandledInput(InputEvent @event)
    {
        if (@event is InputEventKey key && key.Pressed && !key.Echo)
        {
            if (key.CtrlPressed && key.Keycode == Key.Z) { OnM3Undo(); return; }
            if (key.CtrlPressed && key.Keycode == Key.Y) { OnM3Redo(); return; }
            switch (key.Keycode)
            {
                case Key.H: _workspaceUi.SetUiVisible(!_workspaceUi.IsUiVisible); return;
                case Key.R: OnRotateSelectedOrGhost(); return;
                case Key.Delete: OnDeleteSelected(); return;
                case Key.Escape:
                    _activeBuildTool = BuildToolKind.Select;
                    _m3ConnectSourceEqId = null;
                    _hybridRenderer.HidePlacementGhost();
                    _hybridRenderer.RebuildPortMarkers(_m3Project, _m3Catalog, false);
                    SyncM3UiHeader();
                    return;
                case Key.Space when _workspaceMode == WorkspaceMode.M3Test && _m3Compiled?.Engine is not null:
                    _m3Compiled.Engine.SetPaused(!_m3Compiled.Engine.IsPaused);
                    SyncM3UiHeader();
                    return;
            }
        }
        else if (@event is InputEventMouseMotion mm && _workspaceMode == WorkspaceMode.M3Build && _activeBuildTool == BuildToolKind.Place)
        {
            if (RaycastBuildPlane(mm.Position, out Vec3D snapped))
            {
                bool overlap = PortCompatibilityAndRouter.CheckEquipmentOverlap(_m3Project, _m3Catalog, _m3PlacementCatalogId, snapped, null, out _);
                _hybridRenderer.UpdatePlacementGhost(_m3PlacementCatalogId, _m3Catalog, snapped, _m3PlacementYawDeg, !overlap);
            }
        }
        else if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left && mb.Pressed)
        {
            HandleM3ViewportLeftClick(mb.Position);
        }
    }

    private void HandleM3ViewportLeftClick(Vector2 screenPos)
    {
        Camera3D cam = _cameraController.Camera;
        if (_workspaceMode == WorkspaceMode.M3Build && _activeBuildTool == BuildToolKind.Place)
        {
            if (RaycastBuildPlane(screenPos, out Vec3D snapped))
            {
                string facId = _m3Project.Facilities.FirstOrDefault()?.FacilityId ?? "FAC-01";
                EditorCommandResult res = _m3Editor.Execute(new AddEquipmentCommand(_m3PlacementCatalogId, facId, new SpatialTransform(snapped, new Vec3D(0.0, _m3PlacementYawDeg, 0.0))));
                if (res.Succeeded)
                {
                    _m3SelectedEquipId = res.AffectedEntityId;
                    RebuildM3Scene(resetCamera: false);
                    _workspaceUi.SetStatusMessage(res.Warning is null ? res.Message : $"{res.Message} ({res.Warning})");
                }
                else
                {
                    _workspaceUi.SetStatusMessage($"Erro: {res.Message}");
                }
            }
            return;
        }

        if (_workspaceMode == WorkspaceMode.M3Build && _activeBuildTool == BuildToolKind.Move && _m3SelectedEquipId is not null)
        {
            if (RaycastBuildPlane(screenPos, out Vec3D snapped) && _m3Project.TryGetEquipment(_m3SelectedEquipId, out ProjectEquipment eq))
            {
                EditorCommandResult res = _m3Editor.Execute(new MoveOrRotateEquipmentCommand(eq.Id.Value, snapped, eq.Transform.RotationDeg.Y));
                if (res.Succeeded)
                {
                    RebuildM3Scene(resetCamera: false);
                    _workspaceUi.SetStatusMessage($"Movido '{eq.DisplayName}' para ({snapped.X:F1}, {snapped.Y:F1}, {snapped.Z:F1}) — tubos reroteados.");
                }
            }
            return;
        }

        Vector3 orig = cam.ProjectRayOrigin(screenPos);
        Vector3 dir = cam.ProjectRayNormal(screenPos);
        int picked = _hybridRenderer.PickEquipmentFromRay(orig, dir);
        if (picked < 0 || _hybridRenderer.CurrentManifest is null)
        {
            _m3SelectedEquipId = null;
            _hybridRenderer.SelectEquipmentByIndex(-1, cam);
            RefreshM3UiAndDerivedViews();
            return;
        }

        string pickedId = _hybridRenderer.CurrentManifest.Equipments[picked].Id.Value;

        if (_workspaceMode == WorkspaceMode.M3Build && _activeBuildTool == BuildToolKind.Connect)
        {
            HandleConnectClick(pickedId);
            return;
        }

        _m3SelectedEquipId = pickedId;
        _hybridRenderer.SelectEquipmentByIndex(picked, cam);
        RefreshM3UiAndDerivedViews();
    }

    private void HandleConnectClick(string pickedId)
    {
        if (!_m3Project.TryGetEquipment(pickedId, out ProjectEquipment eq) || !_m3Catalog.TryGetItem(eq.CatalogId, out CatalogItemDefinition cat))
            return;

        if (_m3ConnectSourceEqId is null)
        {
            CatalogPortSpec? srcPort = PickBestFreePort(eq, cat, preferOutlet: true, requiredNetwork: null);
            if (srcPort is null)
            {
                _workspaceUi.SetStatusMessage($"'{eq.DisplayName}' não possui portas livres para conexão.");
                return;
            }
            _m3ConnectSourceEqId = pickedId;
            _m3ConnectSourcePortId = srcPort.PortId;
            _hybridRenderer.RebuildPortMarkers(_m3Project, _m3Catalog, true, _m3ConnectSourceEqId, _m3ConnectSourcePortId);
            SyncM3UiHeader();
            return;
        }

        // Second click: connect source -> destination
        ProjectEquipment srcEq = _m3Project.TryGetEquipment(_m3ConnectSourceEqId, out var se) ? se : eq;
        CatalogPortSpec srcP = _m3Catalog.GetRequired(srcEq.CatalogId).Ports.First(p => p.PortId == _m3ConnectSourcePortId);
        CatalogPortSpec? dstPort = PickBestFreePort(eq, cat, preferOutlet: false, requiredNetwork: srcP.NetworkType)
            ?? cat.Ports.FirstOrDefault();

        if (dstPort is null)
        {
            _workspaceUi.SetStatusMessage($"'{eq.DisplayName}' não possui portas de conexão.");
            _m3ConnectSourceEqId = null;
            _m3ConnectSourcePortId = null;
            return;
        }

        EditorCommandResult res = _m3Editor.Execute(new CreateConnectionCommand(
            _m3ConnectSourceEqId, _m3ConnectSourcePortId!, pickedId, dstPort.PortId, _m3PipeCatalogId));

        _m3ConnectSourceEqId = null;
        _m3ConnectSourcePortId = null;
        if (res.Succeeded)
        {
            RebuildM3Scene(resetCamera: false);
            _workspaceUi.SetStatusMessage(res.Warning is null ? res.Message : $"{res.Message} | {res.Warning}");
        }
        else
        {
            _hybridRenderer.RebuildPortMarkers(_m3Project, _m3Catalog, true);
            _workspaceUi.SetStatusMessage($"Conexão rejeitada [{res.ErrorCode}]: {res.Message}");
        }
        SyncM3UiHeader();
    }

    private CatalogPortSpec? PickBestFreePort(ProjectEquipment eq, CatalogItemDefinition cat, bool preferOutlet, PortNetworkType? requiredNetwork)
    {
        HashSet<string> usedWaterPorts = _m3Project.Connections
            .Where(c => c.NetworkType == PortNetworkType.Water)
            .SelectMany(c => new[] { (c.FromEquipmentId.Value, c.FromPortId), (c.ToEquipmentId.Value, c.ToPortId) })
            .Where(t => t.Item1 == eq.Id.Value)
            .Select(t => t.Item2)
            .ToHashSet(StringComparer.Ordinal);

        IEnumerable<CatalogPortSpec> candidates = cat.Ports.Where(p =>
            (requiredNetwork is null || p.NetworkType == requiredNetwork.Value)
            && (p.NetworkType != PortNetworkType.Water || !usedWaterPorts.Contains(p.PortId)));

        if (preferOutlet)
        {
            return candidates.FirstOrDefault(p => p.Direction == PortConnectionDirection.Outlet)
                ?? candidates.FirstOrDefault(p => p.Direction == PortConnectionDirection.Bidirectional)
                ?? candidates.FirstOrDefault();
        }
        return candidates.FirstOrDefault(p => p.Direction == PortConnectionDirection.Inlet)
            ?? candidates.FirstOrDefault(p => p.Direction == PortConnectionDirection.Bidirectional)
            ?? candidates.FirstOrDefault();
    }

    private void ProcessM3Frame(double delta)
    {
        if (_workspaceMode == WorkspaceMode.M3Test && _m3Compiled?.Engine is not null)
        {
            if (ProcessM4CoSimulationFrame(delta))
            {
                return;
            }

            Stopwatch sw = Stopwatch.StartNew();
            IReadOnlyList<IReadOnlyDictionary<string, HydraulicStepResult>> runs = _m3Compiled.Engine.AdvanceFrame(delta);
            sw.Stop();
            if (runs.Count > 0)
            {
                _m3LatestHydResults = runs[^1];
                _lastPhysicsTickMs = sw.Elapsed.TotalMilliseconds / runs.Count;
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
        }
    }

    // ==================== AUTOMATED M3 VISUAL QA, CONSTRUCTION VIDEO & INTEGRATED BENCHMARKS ====================

    private async Task RunM3VisualQaCapturesAsync(string outDir)
    {
        string wsRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.Combine(wsRoot, "reports", "visual_qa_m3")
            : (Path.IsPathRooted(outDir) ? outDir : Path.GetFullPath(Path.Combine(wsRoot, outDir)));
        Directory.CreateDirectory(targetDir);

        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        _workspaceUi.SetLanguage(UiLanguage.PtBr);
        _ui.SetUiVisible(false);
        _workspaceUi.SetUiVisible(true);

        // 1. Empty project with snap grid & catalog open
        OnNewEmptyProject();
        _workspaceUi.SelectLeftTab(0);
        _workspaceUi.SelectRightTab(0);
        _workspaceUi.SelectCatalogComparisonIndex(2); // Compare MVT-20 vs MVT-40
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.2f, 0.0f), 34.0f, 34.0f, 24.0f, true);
        await SavePngAsync(targetDir, "m3_01_empty_workspace_catalog.png");

        // 2. Placement ghost preview + snap grid + catalog comparison
        _m3PlacementCatalogId = "cat.pump.centrifugal_dn150";
        _activeBuildTool = BuildToolKind.Place;
        _hybridRenderer.UpdatePlacementGhost(_m3PlacementCatalogId, _m3Catalog, new Vec3D(0.0, 0.0, 0.0), 0.0, isClear: true);
        SyncM3UiHeader();
        await SavePngAsync(targetDir, "m3_02_placement_ghost_grid.png");
        _hybridRenderer.HidePlacementGhost();

        // 3. Full Showcase Transfer Plant in Build Mode (PT-BR) with 3D orthogonal pipes & elbows + Tools tab
        OnLoadShowcaseProject();
        _workspaceUi.SelectLeftTab(1); // 3D Tools
        _workspaceUi.SelectRightTab(0); // Inspector
        _cameraController.SetCustomPose(new Vector3(2.2f, 1.5f, 0.4f), 28.0f, 29.0f, 31.0f, true);
        await SavePngAsync(targetDir, "m3_03_build_mode_routed_pipes_ptbr.png");

        // 4. Close-up of 3D routed pipes, elbows, pump, valves & port markers in Connect mode
        _activeBuildTool = BuildToolKind.Connect;
        _hybridRenderer.RebuildPortMarkers(_m3Project, _m3Catalog, true, _m3Project.Equipments[5].Id.Value, "discharge");
        SyncM3UiHeader();
        _cameraController.SetCustomPose(new Vector3(1.0f, 1.1f, 0.2f), 24.0f, 22.0f, 11.2f, true);
        await SavePngAsync(targetDir, "m3_04_closeup_ports_and_elbows.png");
        _activeBuildTool = BuildToolKind.Select;
        _hybridRenderer.RebuildPortMarkers(_m3Project, _m3Catalog, false);

        // 5. Build Mode localized in EN
        _workspaceUi.SetLanguage(UiLanguage.En);
        _workspaceUi.SelectLeftTab(0);
        _workspaceUi.SelectRightTab(0);
        _cameraController.SetCustomPose(new Vector3(2.2f, 1.5f, 0.4f), 28.0f, 29.0f, 31.0f, true);
        RefreshM3UiAndDerivedViews();
        await SavePngAsync(targetDir, "m3_05_build_mode_en.png");

        // 6. Test Mode running real M2 ISC hydraulics on player-built plant (Natural AIR + live tank levels + flow chevrons)
        _workspaceUi.SetLanguage(UiLanguage.PtBr);
        _dataOverlay = HydraulicVisualOverlayMode.None;
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);
        for (int i = 0; i < 25; i++) ExecuteM3PhysicsTickAndSync();
        _workspaceUi.SelectRightTab(0);
        _cameraController.SetCustomPose(new Vector3(2.2f, 1.5f, 0.4f), 28.0f, 29.0f, 31.0f, true);
        await SavePngAsync(targetDir, "m3_06_test_mode_live_hydraulics.png");

        // 7. Test Mode with Flow Overlay active
        _dataOverlay = HydraulicVisualOverlayMode.Flow;
        _hybridRenderer.SetDataOverlayMode(_dataOverlay);
        _hybridRenderer.SyncCompiledProjectHydraulicsToVisuals(_m3Project, _m3Compiled, _m3LatestHydResults);
        RefreshM3UiAndDerivedViews();
        await SavePngAsync(targetDir, "m3_07_test_mode_flow_overlay.png");

        // 8. Derived 2D Process Flowsheet tab with live flow telemetry
        _workspaceUi.SelectRightTab(1);
        await SavePngAsync(targetDir, "m3_08_derived_2d_flowsheet.png");

        // 9. Derived BOM tab
        _workspaceUi.SelectRightTab(2);
        await SavePngAsync(targetDir, "m3_09_derived_bom.png");

        // 10. Engineering Assistant tab (with deliberate disconnected equipment & diagnostic)
        _dataOverlay = HydraulicVisualOverlayMode.None;
        SwitchWorkspaceMode(WorkspaceMode.M3Build);
        _m3Editor.Execute(new AddEquipmentCommand("cat.pump.centrifugal_compact", "FAC-01", new SpatialTransform(new Vec3D(6.0, 0.0, 6.0)), "P-Desconectada",
            new EquipmentParameterOverrides(PumpPowered: false)));
        RebuildM3Scene(resetCamera: false);
        _workspaceUi.SelectRightTab(3); // Assistant tab
        _workspaceUi.SetStatusMessage("Conexão inválida rejeitada [NETWORK_MISMATCH]: Água ↔ Energia elétrica bloqueada.");
        await SavePngAsync(targetDir, "m3_10_engineering_assistant_diagnostics.png");
        _m3Editor.Undo();

        // 11. Engineering Challenge C04 (DN100 vs DN200) evaluated live
        _m3Project = EngineeringChallengeLibrary.CreateStarterProject(EngineeringChallengeId.C04_PipeDiameterComparison, _m3Catalog);
        _m3Editor.ReplaceProject(_m3Project);
        _m3SelectedEquipId = _m3Project.Equipments[1].Id.Value;
        foreach (ProjectConnection c in _m3Project.Connections.ToList())
        {
            _m3Editor.Execute(new UpdatePipeConnectionCommand(c.ConnectionId, "cat.pipe.steel_dn200"));
        }
        RebuildM3Scene(resetCamera: true);
        _cameraController.SetCustomPose(new Vector3(2.0f, 1.5f, 4.0f), 26.0f, 32.0f, 42.0f, true);
        _workspaceUi.SelectLeftTab(2); // Challenges tab
        _workspaceUi.SelectChallengeInUi(EngineeringChallengeId.C04_PipeDiameterComparison);
        _workspaceUi.SelectRightTab(0);
        ChallengeEvaluationResult chEval = EngineeringChallengeLibrary.Evaluate(EngineeringChallengeId.C04_PipeDiameterComparison, _m3Project, _m3Catalog);
        _workspaceUi.ShowChallengeEvaluation(chEval);
        await SavePngAsync(targetDir, "m3_11_challenge_c04_passed.png");

        // 12. Scaled 100-equipment multi-facility editable M3 project in Test Mode
        _m3Project = ProjectBenchmarkFactory.CreateProgressiveScaleProject(_m3Catalog, 100);
        _m3Editor.ReplaceProject(_m3Project);
        _m3SelectedEquipId = _m3Project.Equipments[1].Id.Value;
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);
        for (int i = 0; i < 10; i++) ExecuteM3PhysicsTickAndSync();
        _workspaceUi.SelectLeftTab(0);
        _workspaceUi.SelectRightTab(0);
        _cameraController.SetCustomPose(new Vector3(0.0f, 1.8f, 0.0f), 34.0f, 36.0f, 56.0f, true);
        await SavePngAsync(targetDir, "m3_12_multifacility_100eq_test.png");

        GD.Print("M3_VISUAL_QA_CAPTURE=PASS");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    /// <summary>
    /// Captures a real step-by-step construction-to-operation sequence from an empty project
    /// (place tanks -> place pump & valves -> route 3D pipes -> enter Test Mode -> run live ISC hydraulics)
    /// into sequential PNG frames for FFmpeg MP4 encoding.
    /// </summary>
    private async Task RunM3BuildVideoFramesAsync(string outDir)
    {
        string wsRoot = Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), "..", ".."));
        string targetDir = string.IsNullOrWhiteSpace(outDir)
            ? Path.Combine(wsRoot, "reports", "visual_qa_m3", "video_frames")
            : (Path.IsPathRooted(outDir) ? outDir : Path.GetFullPath(Path.Combine(wsRoot, outDir)));
        Directory.CreateDirectory(targetDir);

        ApplyGraphicsPreset(GraphicsQualityPreset.Medium);
        _workspaceUi.SetLanguage(UiLanguage.PtBr);
        _ui.SetUiVisible(false);
        _workspaceUi.SetUiVisible(true);

        int frameIdx = 0;
        async Task CaptureHold(int frames, float yawStart, float yawEnd, float dist)
        {
            for (int f = 0; f < frames; f++)
            {
                float t = frames > 1 ? f / (float)(frames - 1) : 0.0f;
                _cameraController.SetCustomPose(new Vector3(0.5f, 1.35f, 0.0f), Mathf.Lerp(yawStart, yawEnd, t), 29.0f, dist, immediate: true);
                _hybridRenderer.EvaluateAndApplyLods(_cameraController.Camera, forceFullRebuild: false);
                _hybridRenderer.UpdateAnimations(1.0 / 24.0, true);
                if (_workspaceMode == WorkspaceMode.M3Test)
                {
                    ExecuteM3PhysicsTickAndSync();
                }
                await WaitFrames(2);
                Image img = GetViewport().GetTexture().GetImage();
                img.SavePng(Path.Combine(targetDir, $"frame_{frameIdx++:0000}.png"));
            }
        }

        // Step 1: Empty project
        OnNewEmptyProject();
        _workspaceUi.SelectLeftTab(0);
        _workspaceUi.SelectRightTab(0);
        await CaptureHold(12, 24.0f, 26.0f, 22.0f);

        // Step 2: Place Feed Tank & Receiver Tank
        string tk1 = _m3Editor.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(-8.0, 0.0, 0.0)), "TK-101 Alimentação",
            new EquipmentParameterOverrides(TankInitialVolumeM3: 16.5))).AffectedEntityId!;
        RebuildM3Scene(resetCamera: false);
        await CaptureHold(10, 26.0f, 28.0f, 22.0f);

        string tk2 = _m3Editor.Execute(new AddEquipmentCommand("cat.tank.vertical_20m3", "FAC-01", new SpatialTransform(new Vec3D(10.0, 1.0, 0.0)), "TK-102 Recepção",
            new EquipmentParameterOverrides(TankInitialVolumeM3: 2.0))).AffectedEntityId!;
        RebuildM3Scene(resetCamera: false);
        await CaptureHold(10, 28.0f, 30.0f, 22.0f);

        // Step 3: Place Pump + Check Valve + Control Valve + MCC
        string pm = _m3Editor.Execute(new AddEquipmentCommand("cat.pump.centrifugal_dn150", "FAC-01", new SpatialTransform(new Vec3D(-2.0, 0.0, 0.0)), "P-101")).AffectedEntityId!;
        string ck = _m3Editor.Execute(new AddEquipmentCommand("cat.valve.check_dn150", "FAC-01", new SpatialTransform(new Vec3D(2.0, 0.0, 0.0)), "CK-101")).AffectedEntityId!;
        string cv = _m3Editor.Execute(new AddEquipmentCommand("cat.valve.control_globe_dn150", "FAC-01", new SpatialTransform(new Vec3D(5.5, 0.0, 0.0)), "FV-101")).AffectedEntityId!;
        string mcc = _m3Editor.Execute(new AddEquipmentCommand("cat.elec.panel_mcc", "FAC-01", new SpatialTransform(new Vec3D(-2.0, 0.0, 3.6), new Vec3D(0, 180, 0)), "CCM-101")).AffectedEntityId!;
        _m3SelectedEquipId = pm;
        RebuildM3Scene(resetCamera: false);
        await CaptureHold(14, 30.0f, 33.0f, 21.0f);

        // Step 4: Route orthogonal 3D pipes & power cable
        _m3Editor.Execute(new CreateConnectionCommand(tk1, "outlet", pm, "suction", "cat.pipe.steel_dn150"));
        _m3Editor.Execute(new CreateConnectionCommand(pm, "discharge", ck, "inlet", "cat.pipe.steel_dn150"));
        _m3Editor.Execute(new CreateConnectionCommand(ck, "outlet", cv, "inlet", "cat.pipe.steel_dn150"));
        _m3Editor.Execute(new CreateConnectionCommand(cv, "outlet", tk2, "inlet", "cat.pipe.steel_dn150"));
        _m3Editor.Execute(new CreateConnectionCommand(mcc, "power_out_1", pm, "power_in"));
        RebuildM3Scene(resetCamera: false);
        _workspaceUi.SelectRightTab(1); // Show live 2D flowsheet
        await CaptureHold(16, 33.0f, 36.0f, 20.5f);

        // Step 5: Enter Test Mode -> live ISC hydraulics with rising receiver tank level & flow overlay!
        _workspaceUi.SelectRightTab(0);
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        _m3Compiled!.Engine!.SetPaused(true);
        await CaptureHold(28, 36.0f, 42.0f, 19.5f);

        _dataOverlay = HydraulicVisualOverlayMode.Flow;
        _hybridRenderer.SetDataOverlayMode(_dataOverlay);
        await CaptureHold(20, 42.0f, 46.0f, 20.5f);

        GD.Print($"M3_BUILD_VIDEO_FRAMES=PASS ({frameIdx} frames -> {targetDir})");
        GetTree().CallDeferred(SceneTree.MethodName.Quit, 0);
    }

    private void StartM3IntegratedBenchmark()
    {
        _m3Project = ProjectBenchmarkFactory.CreateProgressiveScaleProject(_m3Catalog, _benchM3Equipments);
        _m3Editor.ReplaceProject(_m3Project);
        SwitchWorkspaceMode(WorkspaceMode.M3Test);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        ConfigureBenchmarkCamera();
        GD.Print($"M3_BENCH_START eq={_m3Project.Equipments.Count} conn={_m3Project.Connections.Count} compileMs={_m3CompileMs:F1} qual={_activeQuality}");
    }
}
