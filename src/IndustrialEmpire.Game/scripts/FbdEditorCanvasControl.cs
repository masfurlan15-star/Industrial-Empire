using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using IndustrialEmpire.Core;
using IndustrialEmpire.Core.Automation;
using IndustrialEmpire.Core.Engineering;

namespace IndustrialEmpire.Game;

/// <summary>
/// Interactive 2D visual Function Block Diagram (FBD) canvas for M4 Automation & Control.
/// Supports dragging blocks on snap grid, clicking output->input pins to create typed wires,
/// zoom/pan, compile error highlights, comments, and live Online Monitoring overlays (values, TON ET, CTU CV, PID MV).
/// Follows muted Industrial Empire AIR / ISA-101 visual styling (no arcade neon clutter).
/// </summary>
public partial class FbdEditorCanvasControl : Control
{
    public event Action<string?>? BlockSelected;
    public event Action<string, Vec2D>? BlockMoved;
    public event Action<string, string, string, string>? WireCreateRequested;
    public event Action<string>? WireDeleteRequested;

    private FbdProgramDefinition? _program;
    private VirtualControllerRuntime? _liveController;
    private SignalRegistry? _liveRegistry;
    private IReadOnlyList<ProgramCompileDiagnostic> _diagnostics = [];
    private HashSet<string> _errorBlockIds = new(StringComparer.Ordinal);
    private string? _selectedBlockId;
    private string? _wireSourceBlockId;
    private string? _wireSourcePort;
    private Vector2 _mousePos;
    private bool _onlineMonitorActive;

    // Pan & zoom
    private Vector2 _panOffset = new(24.0f, 24.0f);
    private float _zoom = 1.0f;
    private bool _isPanning;
    private Vector2 _panDragStart;
    private Vector2 _panOffsetStart;

    // Block drag
    private string? _draggingBlockId;
    private Vector2 _dragBlockOffset;
    private Vec2D _dragCurrentWorldPos = Vec2D.Zero;
    private bool _dragMoved;

    private const float BlockWidth = 148.0f;
    private const float HeaderHeight = 22.0f;
    private const float RowHeight = 19.0f;
    private const float PinRadius = 5.0f;

    public string? SelectedBlockId => _selectedBlockId;

    public override void _Ready()
    {
        ClipContents = true;
        FocusMode = FocusModeEnum.Click;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public void SetProgram(
        FbdProgramDefinition? program,
        string? selectedBlockId = null,
        IReadOnlyList<ProgramCompileDiagnostic>? diagnostics = null,
        VirtualControllerRuntime? liveController = null,
        SignalRegistry? liveRegistry = null,
        bool onlineMonitorActive = false)
    {
        _program = program;
        _selectedBlockId = selectedBlockId;
        _diagnostics = diagnostics ?? [];
        _liveController = liveController;
        _liveRegistry = liveRegistry;
        _onlineMonitorActive = onlineMonitorActive;

        _errorBlockIds.Clear();
        for (int i = 0; i < _diagnostics.Count; i++)
        {
            if (_diagnostics[i].Severity == ProgramDiagnosticSeverity.Error && !string.IsNullOrWhiteSpace(_diagnostics[i].BlockId))
            {
                _errorBlockIds.Add(_diagnostics[i].BlockId!);
            }
        }

        QueueRedraw();
    }

    public void RefreshOnlineOverlay(VirtualControllerRuntime? liveController, SignalRegistry? liveRegistry, bool onlineMonitorActive)
    {
        _liveController = liveController;
        _liveRegistry = liveRegistry;
        _onlineMonitorActive = onlineMonitorActive;
        QueueRedraw();
    }

    public void FitViewToProgram()
    {
        if (_program is null || _program.Blocks.Count == 0)
        {
            _panOffset = new Vector2(24.0f, 24.0f);
            _zoom = 1.0f;
            QueueRedraw();
            return;
        }

        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (FbdBlockNode b in _program.Blocks)
        {
            float bx = (float)b.Position2D.X;
            float by = (float)b.Position2D.Y;
            float bh = ComputeBlockHeight(b.Kind);
            minX = MathF.Min(minX, bx);
            minY = MathF.Min(minY, by);
            maxX = MathF.Max(maxX, bx + BlockWidth);
            maxY = MathF.Max(maxY, by + bh);
        }

        Vector2 sz = Size;
        if (sz.X < 60.0f || sz.Y < 60.0f) sz = new Vector2(720.0f, 440.0f);
        float w = MathF.Max(200.0f, maxX - minX + 60.0f);
        float h = MathF.Max(160.0f, maxY - minY + 60.0f);
        _zoom = Math.Clamp(MathF.Min((sz.X - 32.0f) / w, (sz.Y - 32.0f) / h), 0.62f, 1.15f);
        _panOffset = new Vector2(24.0f - minX * _zoom, 24.0f - minY * _zoom);
        QueueRedraw();
    }

    public void ResetView()
    {
        _zoom = 1.0f;
        _panOffset = new Vector2(24.0f, 24.0f);
        QueueRedraw();
    }

    private Vector2 WorldToScreen(Vec2D w) => new((float)w.X * _zoom + _panOffset.X, (float)w.Y * _zoom + _panOffset.Y);
    private Vector2 ScreenToWorld(Vector2 s) => new((s.X - _panOffset.X) / _zoom, (s.Y - _panOffset.Y) / _zoom);

    private static float ComputeBlockHeight(FbdBlockKind kind)
    {
        FbdBlockDescriptor sig = FbdBlockCatalog.Get(kind);
        int rows = Math.Max(1, Math.Max(sig.Inputs.Count, sig.Outputs.Count));
        return HeaderHeight + rows * RowHeight + 24.0f;
    }

    private Rect2 GetBlockScreenRect(FbdBlockNode b)
    {
        Vec2D pos = (_draggingBlockId == b.BlockId) ? _dragCurrentWorldPos : b.Position2D;
        Vector2 tl = WorldToScreen(pos);
        return new Rect2(tl, new Vector2(BlockWidth * _zoom, ComputeBlockHeight(b.Kind) * _zoom));
    }

    private Vector2 GetPinScreenPos(FbdBlockNode b, bool isOutput, int portIndex)
    {
        Rect2 r = GetBlockScreenRect(b);
        float x = isOutput ? r.End.X : r.Position.X;
        float y = r.Position.Y + (HeaderHeight + 10.0f + portIndex * RowHeight) * _zoom;
        return new Vector2(x, y);
    }

    public override void _GuiInput(InputEvent @event)
    {
        if (_program is null) return;

        if (@event is InputEventMouseButton mb)
        {
            _mousePos = mb.Position;

            if (mb.ButtonIndex == MouseButton.WheelUp && mb.Pressed)
            {
                ZoomAround(mb.Position, 1.10f);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.WheelDown && mb.Pressed)
            {
                ZoomAround(mb.Position, 1.0f / 1.10f);
                AcceptEvent();
                return;
            }
            if (mb.ButtonIndex == MouseButton.Middle || (mb.ButtonIndex == MouseButton.Right && mb.ShiftPressed))
            {
                if (mb.Pressed)
                {
                    _isPanning = true;
                    _panDragStart = mb.Position;
                    _panOffsetStart = _panOffset;
                }
                else
                {
                    _isPanning = false;
                }
                AcceptEvent();
                return;
            }

            if (mb.ButtonIndex == MouseButton.Right && mb.Pressed)
            {
                // Cancel active wire drag OR delete wire under cursor
                if (_wireSourceBlockId is not null)
                {
                    _wireSourceBlockId = null;
                    _wireSourcePort = null;
                    QueueRedraw();
                    AcceptEvent();
                    return;
                }
                string? hitWire = HitTestWire(mb.Position);
                if (hitWire is not null)
                {
                    WireDeleteRequested?.Invoke(hitWire);
                    AcceptEvent();
                    return;
                }
            }

            if (mb.ButtonIndex == MouseButton.Left)
            {
                if (mb.Pressed)
                {
                    // 1. Check output pins first (start wire)
                    if (TryHitTestPin(mb.Position, isOutput: true, out string outBlk, out string outPort))
                    {
                        _wireSourceBlockId = outBlk;
                        _wireSourcePort = outPort;
                        QueueRedraw();
                        AcceptEvent();
                        return;
                    }

                    // 2. Check input pins (complete wire if wiring active)
                    if (_wireSourceBlockId is not null && _wireSourcePort is not null
                        && TryHitTestPin(mb.Position, isOutput: false, out string inBlk, out string inPort))
                    {
                        WireCreateRequested?.Invoke(_wireSourceBlockId, _wireSourcePort, inBlk, inPort);
                        _wireSourceBlockId = null;
                        _wireSourcePort = null;
                        QueueRedraw();
                        AcceptEvent();
                        return;
                    }

                    // 3. Cancel active wire if clicking elsewhere
                    _wireSourceBlockId = null;
                    _wireSourcePort = null;

                    // 4. Hit test blocks (top-most first)
                    for (int i = _program.Blocks.Count - 1; i >= 0; i--)
                    {
                        FbdBlockNode b = _program.Blocks[i];
                        Rect2 rect = GetBlockScreenRect(b);
                        if (rect.HasPoint(mb.Position))
                        {
                            _selectedBlockId = b.BlockId;
                            _draggingBlockId = b.BlockId;
                            Vector2 wClick = ScreenToWorld(mb.Position);
                            _dragBlockOffset = new Vector2((float)b.Position2D.X - wClick.X, (float)b.Position2D.Y - wClick.Y);
                            _dragCurrentWorldPos = b.Position2D;
                            _dragMoved = false;
                            BlockSelected?.Invoke(b.BlockId);
                            QueueRedraw();
                            AcceptEvent();
                            return;
                        }
                    }

                    // Empty canvas click: start pan if dragging, deselect block
                    _selectedBlockId = null;
                    BlockSelected?.Invoke(null);
                    _isPanning = true;
                    _panDragStart = mb.Position;
                    _panOffsetStart = _panOffset;
                    QueueRedraw();
                    AcceptEvent();
                }
                else
                {
                    _isPanning = false;
                    if (_draggingBlockId is not null)
                    {
                        string movedId = _draggingBlockId;
                        Vec2D finalPos = _dragCurrentWorldPos;
                        bool didMove = _dragMoved;
                        _draggingBlockId = null;
                        if (didMove)
                        {
                            BlockMoved?.Invoke(movedId, finalPos);
                        }
                        QueueRedraw();
                        AcceptEvent();
                    }
                }
            }
        }
        else if (@event is InputEventMouseMotion mm)
        {
            _mousePos = mm.Position;
            if (_isPanning)
            {
                _panOffset = _panOffsetStart + (mm.Position - _panDragStart);
                QueueRedraw();
                AcceptEvent();
            }
            else if (_draggingBlockId is not null)
            {
                Vector2 w = ScreenToWorld(mm.Position) + _dragBlockOffset;
                double sx = Math.Round(w.X / 10.0) * 10.0;
                double sy = Math.Round(w.Y / 10.0) * 10.0;
                _dragCurrentWorldPos = new Vec2D(sx, sy);
                _dragMoved = true;
                QueueRedraw();
                AcceptEvent();
            }
            else if (_wireSourceBlockId is not null)
            {
                QueueRedraw();
            }
        }
    }

    private void ZoomAround(Vector2 pivotScreen, float factor)
    {
        float newZoom = Math.Clamp(_zoom * factor, 0.50f, 1.85f);
        Vector2 worldBefore = ScreenToWorld(pivotScreen);
        _zoom = newZoom;
        _panOffset = pivotScreen - worldBefore * _zoom;
        QueueRedraw();
    }

    private bool TryHitTestPin(Vector2 pos, bool isOutput, out string blockId, out string portName)
    {
        blockId = "";
        portName = "";
        if (_program is null) return false;

        float hitR = MathF.Max(11.0f, PinRadius * _zoom * 2.1f);
        foreach (FbdBlockNode b in _program.Blocks)
        {
            FbdBlockDescriptor sig = FbdBlockCatalog.Get(b.Kind);
            IReadOnlyList<FbdPortSpec> ports = isOutput ? sig.Outputs : sig.Inputs;
            for (int i = 0; i < ports.Count; i++)
            {
                Vector2 p = GetPinScreenPos(b, isOutput, i);
                if (p.DistanceTo(pos) <= hitR)
                {
                    blockId = b.BlockId;
                    portName = ports[i].Name;
                    return true;
                }
            }
        }
        return false;
    }

    private string? HitTestWire(Vector2 pos)
    {
        if (_program is null) return null;
        foreach (FbdWire w in _program.Wires)
        {
            if (!TryGetWireEndpoints(w, out Vector2 a, out Vector2 b, out _)) continue;
            float midX = (a.X + b.X) * 0.5f;
            Vector2 p1 = new(midX, a.Y);
            Vector2 p2 = new(midX, b.Y);
            if (DistToSegment(pos, a, p1) < 8.0f || DistToSegment(pos, p1, p2) < 8.0f || DistToSegment(pos, p2, b) < 8.0f)
            {
                return w.WireId;
            }
        }
        return null;
    }

    private static float DistToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lenSq = ab.LengthSquared();
        if (lenSq < 1e-4f) return p.DistanceTo(a);
        float t = Math.Clamp((p - a).Dot(ab) / lenSq, 0.0f, 1.0f);
        return p.DistanceTo(a + ab * t);
    }

    private bool TryGetWireEndpoints(FbdWire w, out Vector2 start, out Vector2 end, out SignalDataType portType)
    {
        start = Vector2.Zero;
        end = Vector2.Zero;
        portType = SignalDataType.Bool;
        if (_program is null) return false;
        if (!_program.TryGetBlock(w.FromBlockId, out FbdBlockNode? src) || !_program.TryGetBlock(w.ToBlockId, out FbdBlockNode? dst))
            return false;

        FbdBlockDescriptor sSig = FbdBlockCatalog.Get(src.Kind);
        FbdBlockDescriptor dSig = FbdBlockCatalog.Get(dst.Kind);
        int sIdx = -1, dIdx = -1;
        for (int i = 0; i < sSig.Outputs.Count; i++)
            if (string.Equals(sSig.Outputs[i].Name, w.FromPort, StringComparison.Ordinal)) { sIdx = i; portType = sSig.Outputs[i].DataType; break; }
        for (int i = 0; i < dSig.Inputs.Count; i++)
            if (string.Equals(dSig.Inputs[i].Name, w.ToPort, StringComparison.Ordinal)) { dIdx = i; break; }
        if (sIdx < 0 || dIdx < 0) return false;

        start = GetPinScreenPos(src, isOutput: true, sIdx);
        end = GetPinScreenPos(dst, isOutput: false, dIdx);
        return true;
    }

    public override void _Draw()
    {
        Rect2 bounds = new(Vector2.Zero, Size);
        // ISA-101 muted dark-slate canvas background
        DrawRect(bounds, new Color("#11161C"));

        // Engineering grid
        float step = 20.0f * _zoom;
        if (step >= 8.0f)
        {
            Color minor = new(0.22f, 0.27f, 0.33f, 0.28f);
            Color major = new(0.28f, 0.35f, 0.42f, 0.45f);
            float ox = _panOffset.X % step;
            float oy = _panOffset.Y % step;
            int idx = 0;
            for (float x = ox; x < Size.X; x += step, idx++)
                DrawLine(new Vector2(x, 0), new Vector2(x, Size.Y), (idx % 5 == 0) ? major : minor, 1.0f);
            idx = 0;
            for (float y = oy; y < Size.Y; y += step, idx++)
                DrawLine(new Vector2(0, y), new Vector2(Size.X, y), (idx % 5 == 0) ? major : minor, 1.0f);
        }

        Font font = ThemeDB.FallbackFont;
        int fSmall = Math.Clamp((int)MathF.Round(10.0f * _zoom), 8, 14);
        int fTitle = Math.Clamp((int)MathF.Round(11.0f * _zoom), 9, 15);

        if (_program is null)
        {
            DrawString(font, new Vector2(20, 34), "Nenhum controlador / programa FBD selecionado.", HorizontalAlignment.Left, -1, 13, new Color("#9FB1C0"));
            return;
        }

        // 1. Draw Wires
        foreach (FbdWire w in _program.Wires)
        {
            if (!TryGetWireEndpoints(w, out Vector2 a, out Vector2 b, out SignalDataType pType)) continue;
            Color wireCol = GetTypeColor(pType);
            float width = 2.0f * _zoom;

            if (_onlineMonitorActive && _liveController is not null)
            {
                FbdBlockDescriptor sSig = FbdBlockCatalog.Get(_program.Blocks.First(bl => bl.BlockId == w.FromBlockId).Kind);
                int outIdx = 0;
                for (int k = 0; k < sSig.Outputs.Count; k++)
                    if (sSig.Outputs[k].Name == w.FromPort) { outIdx = k; break; }

                if (_liveController.TryGetBlockOutput(w.FromBlockId, outIdx, out SignalValue liveVal))
                {
                    if (!liveVal.IsGoodOrForced)
                    {
                        wireCol = new Color("#D46A56");
                    }
                    else if (liveVal.DataType == SignalDataType.Bool)
                    {
                        wireCol = liveVal.BoolValue ? new Color("#55B8DC") : new Color("#475563");
                        width = liveVal.BoolValue ? 2.8f * _zoom : 1.7f * _zoom;
                    }
                    else
                    {
                        wireCol = new Color("#D8A657");
                        width = 2.3f * _zoom;
                    }
                }
            }

            DrawOrthogonalWire(a, b, wireCol, width);
        }

        // 2. Active wire preview while connecting
        if (_wireSourceBlockId is not null && _wireSourcePort is not null
            && _program.TryGetBlock(_wireSourceBlockId, out FbdBlockNode? srcB))
        {
            FbdBlockDescriptor sig = FbdBlockCatalog.Get(srcB.Kind);
            int idx = 0;
            for (int k = 0; k < sig.Outputs.Count; k++)
                if (sig.Outputs[k].Name == _wireSourcePort) { idx = k; break; }
            Vector2 pStart = GetPinScreenPos(srcB, isOutput: true, idx);
            DrawOrthogonalWire(pStart, _mousePos, new Color("#E0B85C"), 2.2f * _zoom);
        }

        // 3. Draw Blocks
        foreach (FbdBlockNode b in _program.Blocks)
        {
            DrawBlock(b, font, fTitle, fSmall);
        }

        // 4. Online Monitor / Canvas Status Stamp (top-right corner)
        string badge = _onlineMonitorActive
            ? $"ONLINE MONITOR • {_liveController?.DisplayName ?? ""} ({_liveController?.RunState}) • Scans: {_liveController?.ExecutedScans ?? 0}"
            : $"FBD CANVAS • {_program.Blocks.Count} blocos | {_program.Wires.Count} fios | Zoom {_zoom * 100:F0}%";
        Color badgeCol = _onlineMonitorActive ? new Color("#65B8D6") : new Color("#8EA3B5");
        DrawString(font, new Vector2(12, Size.Y - 10), badge, HorizontalAlignment.Left, -1, 11, badgeCol);
    }

    private void DrawOrthogonalWire(Vector2 a, Vector2 b, Color col, float width)
    {
        float midX = b.X >= a.X + 16.0f
            ? (a.X + b.X) * 0.5f
            : a.X + 18.0f * _zoom;
        if (b.X >= a.X + 16.0f)
        {
            DrawLine(a, new Vector2(midX, a.Y), col, width, true);
            DrawLine(new Vector2(midX, a.Y), new Vector2(midX, b.Y), col, width, true);
            DrawLine(new Vector2(midX, b.Y), b, col, width, true);
        }
        else
        {
            // Feedback loop routing neatly around below/above
            float loopY = MathF.Min(a.Y, b.Y) - 24.0f * _zoom;
            float leftX = b.X - 18.0f * _zoom;
            DrawLine(a, new Vector2(midX, a.Y), col, width, true);
            DrawLine(new Vector2(midX, a.Y), new Vector2(midX, loopY), col, width, true);
            DrawLine(new Vector2(midX, loopY), new Vector2(leftX, loopY), col, width, true);
            DrawLine(new Vector2(leftX, loopY), new Vector2(leftX, b.Y), col, width, true);
            DrawLine(new Vector2(leftX, b.Y), b, col, width, true);
        }
        // Small arrowhead at destination
        DrawCircle(b, 3.2f * _zoom, col);
    }

    private void DrawBlock(FbdBlockNode b, Font font, int fTitle, int fSmall)
    {
        FbdBlockDescriptor sig = FbdBlockCatalog.Get(b.Kind);
        Rect2 r = GetBlockScreenRect(b);
        bool isSel = string.Equals(_selectedBlockId, b.BlockId, StringComparison.Ordinal);
        bool hasErr = _errorBlockIds.Contains(b.BlockId);

        // Shadow & Body
        DrawRect(new Rect2(r.Position + new Vector2(2, 2), r.Size), new Color(0, 0, 0, 0.35f));
        DrawRect(r, new Color("#1B232C"));

        // Header strip
        Rect2 hdr = new(r.Position, new Vector2(r.Size.X, HeaderHeight * _zoom));
        DrawRect(hdr, GetCategoryHeaderColor(sig.Category));

        // Border (error overrides normal; selection highlights in warm gold)
        Color borderCol = hasErr
            ? new Color("#DC6352")
            : (isSel ? new Color("#E0B85C") : new Color("#3A4754"));
        DrawRect(r, borderCol, filled: false, width: (isSel || hasErr) ? 2.2f : 1.1f);

        // Header title
        string hdrText = string.IsNullOrWhiteSpace(b.Label) ? sig.Code : b.Label;
        if (hdrText.Length > 18) hdrText = hdrText[..17] + "…";
        DrawString(font, r.Position + new Vector2(6 * _zoom, 15 * _zoom), hdrText, HorizontalAlignment.Left, r.Size.X - 12 * _zoom, fTitle, new Color("#EFF4F8"));

        // Input pins & labels
        for (int i = 0; i < sig.Inputs.Count; i++)
        {
            FbdPortSpec p = sig.Inputs[i];
            Vector2 pinPos = GetPinScreenPos(b, isOutput: false, i);
            DrawCircle(pinPos, PinRadius * _zoom, GetTypeColor(p.DataType));
            DrawString(font, pinPos + new Vector2(8 * _zoom, 4 * _zoom), p.Name, HorizontalAlignment.Left, -1, fSmall, new Color("#BCCAD6"));
        }

        // Output pins & labels
        for (int i = 0; i < sig.Outputs.Count; i++)
        {
            FbdPortSpec p = sig.Outputs[i];
            Vector2 pinPos = GetPinScreenPos(b, isOutput: true, i);
            DrawCircle(pinPos, PinRadius * _zoom, GetTypeColor(p.DataType));
            DrawString(font, pinPos + new Vector2(-72 * _zoom, 4 * _zoom), p.Name, HorizontalAlignment.Right, 64 * _zoom, fSmall, new Color("#BCCAD6"));
        }

        // Footer parameter / Online Monitoring live value strip!
        string footer = BuildFooterText(b);
        Color footCol = new("#8FA5B8");
        if (_onlineMonitorActive && _liveController is not null)
        {
            (string liveText, Color liveCol) = BuildOnlineStatus(b);
            if (!string.IsNullOrEmpty(liveText))
            {
                footer = liveText;
                footCol = liveCol;
            }
        }
        Rect2 footRect = new(new Vector2(r.Position.X + 2, r.End.Y - 20 * _zoom), new Vector2(r.Size.X - 4, 18 * _zoom));
        DrawRect(footRect, new Color("#131920"));
        DrawString(font, footRect.Position + new Vector2(4 * _zoom, 13 * _zoom), footer, HorizontalAlignment.Left, footRect.Size.X - 6 * _zoom, fSmall, footCol);

        // Optional comment subtitle below block
        if (!string.IsNullOrWhiteSpace(b.Comment))
        {
            string cmt = b.Comment.Length > 26 ? b.Comment[..25] + "…" : b.Comment;
            DrawString(font, new Vector2(r.Position.X + 2, r.End.Y + 12 * _zoom), $"// {cmt}", HorizontalAlignment.Left, -1, Math.Max(8, fSmall - 1), new Color("#6F8395"));
        }
    }

    private static string BuildFooterText(FbdBlockNode b)
    {
        return b.Kind switch
        {
            FbdBlockKind.ConstBool => b.Parameters.BoolConst ? "CONST: TRUE" : "CONST: FALSE",
            FbdBlockKind.ConstInt => $"CONST: {b.Parameters.IntConst}",
            FbdBlockKind.ConstReal => $"CONST: {b.Parameters.RealConst:F2}",
            FbdBlockKind.TagRead or FbdBlockKind.TagWrite or FbdBlockKind.PumpDrive or FbdBlockKind.ValveDrive =>
                ShortTag(b.Parameters.TagId),
            FbdBlockKind.Ton or FbdBlockKind.Tof or FbdBlockKind.Tp => $"PT={b.Parameters.PresetTimeSec:F1}s",
            FbdBlockKind.Ctu or FbdBlockKind.Ctd => $"PV={b.Parameters.PresetCount}",
            FbdBlockKind.Hysteresis or FbdBlockKind.OnOffControl => $"[{b.Parameters.LowThreshold:F0}..{b.Parameters.HighThreshold:F0}]",
            FbdBlockKind.PidDiscrete => $"Kp={b.Parameters.Kp:F2} Ki={b.Parameters.Ki:F2}",
            _ => b.Kind.ToString()
        };
    }

    private (string Text, Color Col) BuildOnlineStatus(FbdBlockNode b)
    {
        if (_liveController is null) return ("", Colors.White);

        if (b.Kind is FbdBlockKind.Ton or FbdBlockKind.Tof or FbdBlockKind.Tp)
        {
            if (_liveController.TryGetBlockState(b.BlockId, out BlockRuntimeState st)
                && _liveController.TryGetBlockOutput(b.BlockId, 0, out SignalValue qv))
            {
                return ($"ET {st.ElapsedSeconds:F1}/{b.Parameters.PresetTimeSec:F1}s Q={(qv.BoolValue ? 1 : 0)}",
                    qv.BoolValue ? new Color("#55C2A2") : new Color("#E0B85C"));
            }
        }
        if (b.Kind is FbdBlockKind.Ctu or FbdBlockKind.Ctd)
        {
            if (_liveController.TryGetBlockState(b.BlockId, out BlockRuntimeState st))
                return ($"CV={st.CounterValue}/{b.Parameters.PresetCount}", new Color("#98C379"));
        }
        if (b.Kind == FbdBlockKind.PidDiscrete)
        {
            if (_liveController.TryGetBlockOutput(b.BlockId, 0, out SignalValue mv)
                && _liveController.TryGetBlockOutput(b.BlockId, 1, out SignalValue sat))
            {
                return ($"MV={mv.RealValue:F2}{(sat.BoolValue ? " [SAT]" : "")}",
                    sat.BoolValue ? new Color("#E0A24C") : new Color("#65B8D6"));
            }
        }
        if (b.Kind == FbdBlockKind.TagWrite && !string.IsNullOrWhiteSpace(b.Parameters.TagId) && _liveRegistry is not null)
        {
            SignalValue v = _liveRegistry.Read(b.Parameters.TagId);
            return (FormatLiveVal(v), v.Quality == SignalQuality.ForcedTest ? new Color("#E0A84C") : new Color("#65B8D6"));
        }
        if (_liveController.TryGetBlockOutput(b.BlockId, 0, out SignalValue out0))
        {
            Color col = !out0.IsGoodOrForced
                ? new Color("#DE6B58")
                : (out0.Quality == SignalQuality.ForcedTest
                    ? new Color("#E0A84C")
                    : (out0.DataType == SignalDataType.Bool
                        ? (out0.BoolValue ? new Color("#55C2A2") : new Color("#8A9AA8"))
                        : new Color("#D8A657")));
            return (FormatLiveVal(out0), col);
        }
        return ("", Colors.White);
    }

    private static string FormatLiveVal(SignalValue v)
    {
        string q = v.Quality == SignalQuality.ForcedTest ? " [F]" : (!v.IsGoodOrForced ? " [BAD]" : "");
        return v.DataType switch
        {
            SignalDataType.Bool => (v.BoolValue ? "TRUE" : "FALSE") + q,
            SignalDataType.Int => v.IntValue.ToString(CultureInfo.InvariantCulture) + q,
            _ => v.RealValue.ToString("F2", CultureInfo.InvariantCulture) + q
        };
    }

    private static string ShortTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return "(sem tag)";
        return tag.Length <= 20 ? tag : "…" + tag[^19..];
    }

    private static Color GetTypeColor(SignalDataType dt) => dt switch
    {
        SignalDataType.Bool => new Color("#58A6C8"),
        SignalDataType.Int => new Color("#8EB372"),
        _ => new Color("#D49B4B")
    };

    private static Color GetCategoryHeaderColor(FbdBlockCategory cat) => cat switch
    {
        FbdBlockCategory.InstrumentationAndIO => new Color("#2A485E"),
        FbdBlockCategory.Logic => new Color("#2E4D45"),
        FbdBlockCategory.Comparison => new Color("#3B4E5C"),
        FbdBlockCategory.Math => new Color("#52452B"),
        FbdBlockCategory.MemoryAndEdge => new Color("#433C59"),
        FbdBlockCategory.Timers => new Color("#5A422E"),
        FbdBlockCategory.Counters => new Color("#3A4F38"),
        FbdBlockCategory.AnalogConditioning => new Color("#3D4E4F"),
        FbdBlockCategory.Actuation => new Color("#2B525A"),
        FbdBlockCategory.Control => new Color("#5C3A34"),
        _ => new Color("#333F4B")
    };
}
