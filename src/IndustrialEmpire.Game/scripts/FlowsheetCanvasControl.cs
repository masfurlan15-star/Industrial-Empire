using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using IndustrialEmpire.Core.Engineering;

namespace IndustrialEmpire.Game;

/// <summary>
/// Interactive 2D Process Flowsheet (PFD) schematic control derived directly from IndustrialProject.
/// - Clicking a node selects it and focuses the 3D camera on the authoritative equipment.
/// - Dragging a node repositions ONLY its 2D schematic coordinate (never mutates 3D Transform or physics!).
/// </summary>
public partial class FlowsheetCanvasControl : Control
{
    public event Action<string>? NodeSelected;
    public event Action<string, Vec2D>? NodePositionCommitted;

    private ProcessFlowsheetGraph? _graph;
    private string? _selectedId;
    private string? _draggingId;
    private Vector2 _dragOffset;
    private Vector2 _dragCurrentPos;
    private bool _didDragMove;
    private Vector2 _viewOffset = new(12.0f, 16.0f);
    private float _viewScale = 0.72f;

    public FlowsheetCanvasControl()
    {
        CustomMinimumSize = new Vector2(280.0f, 340.0f);
        SizeFlagsHorizontal = SizeFlags.ExpandFill;
        SizeFlagsVertical = SizeFlags.ExpandFill;
        ClipContents = true;
        MouseFilter = MouseFilterEnum.Stop;
    }

    public void SetGraph(ProcessFlowsheetGraph? graph, string? selectedEquipmentId)
    {
        _graph = graph;
        _selectedId = selectedEquipmentId;
        AutoFitIfEmptyDrag();
        QueueRedraw();
    }

    public void SetSelected(string? selectedEquipmentId)
    {
        _selectedId = selectedEquipmentId;
        QueueRedraw();
    }

    private void AutoFitIfEmptyDrag()
    {
        if (_graph is null || _graph.Nodes.Count == 0 || _draggingId is not null) return;
        float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
        foreach (FlowsheetNode n in _graph.Nodes)
        {
            float x = (float)n.Position2D.X;
            float y = (float)n.Position2D.Y;
            if (x < minX) minX = x;
            if (x > maxX) maxX = x;
            if (y < minY) minY = y;
            if (y > maxY) maxY = y;
        }
        float w = Math.Max(220.0f, maxX - minX + 140.0f);
        float h = Math.Max(180.0f, maxY - minY + 120.0f);
        Vector2 avail = Size.X > 40.0f ? Size : CustomMinimumSize;
        _viewScale = Math.Clamp(Math.Min((avail.X - 24.0f) / w, (avail.Y - 24.0f) / h), 0.35f, 1.05f);
        _viewOffset = new Vector2(18.0f - (minX - 45.0f) * _viewScale, 18.0f - (minY - 35.0f) * _viewScale);
    }

    private Vector2 GraphToScreen(Vec2D p) => new((float)p.X * _viewScale + _viewOffset.X, (float)p.Y * _viewScale + _viewOffset.Y);
    private Vec2D ScreenToGraph(Vector2 s) => new((s.X - _viewOffset.X) / _viewScale, (s.Y - _viewOffset.Y) / _viewScale);

    public override void _GuiInput(InputEvent @event)
    {
        if (_graph is null) return;

        if (@event is InputEventMouseButton mb && mb.ButtonIndex == MouseButton.Left)
        {
            if (mb.Pressed)
            {
                FlowsheetNode? hit = HitTest(mb.Position);
                if (hit is not null)
                {
                    _selectedId = hit.EquipmentId;
                    _draggingId = hit.EquipmentId;
                    _didDragMove = false;
                    Vector2 scr = GraphToScreen(hit.Position2D);
                    _dragOffset = scr - mb.Position;
                    _dragCurrentPos = scr;
                    NodeSelected?.Invoke(hit.EquipmentId);
                    QueueRedraw();
                    AcceptEvent();
                }
            }
            else if (_draggingId is not null)
            {
                if (_didDragMove)
                {
                    Vec2D newGraphPos = ScreenToGraph(_dragCurrentPos);
                    NodePositionCommitted?.Invoke(_draggingId, newGraphPos);
                }
                _draggingId = null;
                _didDragMove = false;
                QueueRedraw();
                AcceptEvent();
            }
        }
        else if (@event is InputEventMouseMotion mm && _draggingId is not null)
        {
            _dragCurrentPos = mm.Position + _dragOffset;
            _didDragMove = true;
            QueueRedraw();
            AcceptEvent();
        }
    }

    private FlowsheetNode? HitTest(Vector2 screenPos)
    {
        if (_graph is null) return null;
        float halfW = 46.0f * _viewScale;
        float halfH = 22.0f * _viewScale;
        for (int i = _graph.Nodes.Count - 1; i >= 0; i--)
        {
            FlowsheetNode n = _graph.Nodes[i];
            Vector2 ctr = GraphToScreen(n.Position2D);
            Rect2 rect = new(ctr.X - halfW, ctr.Y - halfH, halfW * 2.0f, halfH * 2.0f);
            if (rect.HasPoint(screenPos)) return n;
        }
        return null;
    }

    public override void _Draw()
    {
        Vector2 sz = Size;
        DrawRect(new Rect2(Vector2.Zero, sz), new Color("#12171D"), filled: true);

        // Subtle engineering blueprint grid
        Color gridCol = new(0.22f, 0.27f, 0.33f, 0.35f);
        for (float x = 20.0f; x < sz.X; x += 24.0f) DrawLine(new Vector2(x, 0), new Vector2(x, sz.Y), gridCol, 1.0f);
        for (float y = 20.0f; y < sz.Y; y += 24.0f) DrawLine(new Vector2(0, y), new Vector2(sz.X, y), gridCol, 1.0f);

        Font font = ThemeDB.FallbackFont;
        if (_graph is null || _graph.Nodes.Count == 0)
        {
            DrawString(font, new Vector2(14, 34), "PFD vazio — adicione equipamentos no 3D.", HorizontalAlignment.Left, sz.X - 24, 12, new Color("#8A96A3"));
            return;
        }

        Dictionary<string, Vector2> centers = new(StringComparer.Ordinal);
        foreach (FlowsheetNode n in _graph.Nodes)
        {
            centers[n.EquipmentId] = (_draggingId == n.EquipmentId && _didDragMove)
                ? _dragCurrentPos
                : GraphToScreen(n.Position2D);
        }

        // Draw directed edges (orthogonal elbow routing on 2D schematic)
        foreach (FlowsheetEdge e in _graph.Edges)
        {
            if (!centers.TryGetValue(e.FromEquipmentId, out Vector2 a) || !centers.TryGetValue(e.ToEquipmentId, out Vector2 b))
                continue;

            Color lineCol = e.NetworkType switch
            {
                PortNetworkType.Power => new Color("#C8A24A"),
                PortNetworkType.Signal => new Color("#5AA89B"),
                _ => Math.Abs(e.LiveFlowM3h) > 0.5 ? new Color("#4BA3C7") : new Color("#7C8A96")
            };

            float midX = (a.X + b.X) * 0.5f;
            Vector2 m1 = new(midX, a.Y);
            Vector2 m2 = new(midX, b.Y);
            DrawLine(a, m1, lineCol, 2.0f, antialiased: true);
            DrawLine(m1, m2, lineCol, 2.0f, antialiased: true);
            DrawLine(m2, b, lineCol, 2.0f, antialiased: true);

            // Direction arrowhead at midpoint
            Vector2 arrowPos = (m1 + m2) * 0.5f;
            float dir = (b.X >= a.X) ? 1.0f : -1.0f;
            if (e.IsReverseFlow) dir = -dir;
            Vector2[] tri =
            {
                new(arrowPos.X + 5.0f * dir, arrowPos.Y),
                new(arrowPos.X - 4.0f * dir, arrowPos.Y - 4.0f),
                new(arrowPos.X - 4.0f * dir, arrowPos.Y + 4.0f)
            };
            DrawColoredPolygon(tri, lineCol);

            if (e.NetworkType == PortNetworkType.Water)
            {
                string edgeTxt = Math.Abs(e.LiveFlowM3h) > 0.05
                    ? $"{e.LiveFlowM3h:F1} m³/h"
                    : $"DN{e.NominalDiameterMm} {e.LengthMeters:F1}m";
                DrawString(font, new Vector2(arrowPos.X - 24.0f, arrowPos.Y - 6.0f), edgeTxt, HorizontalAlignment.Left, 90, 9, new Color("#C7D4DF"));
            }
        }

        // Draw equipment schematic symbols
        float boxW = Math.Max(58.0f, 84.0f * _viewScale);
        float boxH = Math.Max(30.0f, 40.0f * _viewScale);

        foreach (FlowsheetNode n in _graph.Nodes)
        {
            Vector2 c = centers[n.EquipmentId];
            bool isSel = string.Equals(n.EquipmentId, _selectedId, StringComparison.Ordinal);

            Color fill = n.Role switch
            {
                PhysicalEquipmentRole.Tank or PhysicalEquipmentRole.Reservoir => new Color("#1F3545"),
                PhysicalEquipmentRole.Pump => new Color("#263A32"),
                PhysicalEquipmentRole.Valve => new Color("#3B3224"),
                PhysicalEquipmentRole.Consumer => new Color("#35283C"),
                PhysicalEquipmentRole.PowerSource => new Color("#3A3521"),
                _ => new Color("#232B33")
            };
            Color border = isSel ? new Color("#E0B24C") : (n.HasAlarm ? new Color("#D4644E") : new Color("#5B6B7A"));

            Rect2 box = new(c.X - boxW * 0.5f, c.Y - boxH * 0.5f, boxW, boxH);
            DrawRect(box, fill, filled: true);
            DrawRect(box, border, filled: false, width: isSel ? 2.5f : 1.4f);

            string shortName = n.DisplayName.Length > 13 ? n.DisplayName[..12] + "…" : n.DisplayName;
            DrawString(font, new Vector2(box.Position.X + 4.0f, box.Position.Y + 13.0f), shortName, HorizontalAlignment.Left, boxW - 8.0f, 10, new Color("#E6EDF3"));
            DrawString(font, new Vector2(box.Position.X + 4.0f, box.Position.Y + 26.0f), n.TelemetryShort, HorizontalAlignment.Left, boxW - 8.0f, 9, n.HasAlarm ? new Color("#F2A08D") : new Color("#9AB3C7"));
        }
    }
}
