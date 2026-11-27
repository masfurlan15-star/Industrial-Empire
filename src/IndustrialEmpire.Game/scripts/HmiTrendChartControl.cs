using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;
using IndustrialEmpire.Core.Automation;

namespace IndustrialEmpire.Game;

/// <summary>
/// ISA-101 High-Performance HMI trend plot control.
/// Displays up to 4 process signals with muted industrial curves, numeric readouts, and reference gridlines.
/// </summary>
public partial class HmiTrendChartControl : Control
{
    public sealed record TrendSeries(string Label, string Unit, Color LineColor, IReadOnlyList<TrendSamplePoint> Points, double MinVal, double MaxVal);

    private readonly List<TrendSeries> _series = [];
    private string _title = "Tendências de Processo (ISA-101)";

    public override void _Ready()
    {
        ClipContents = true;
        CustomMinimumSize = new Vector2(260, 175);
    }

    public void SetTrends(string title, IReadOnlyList<TrendSeries> series)
    {
        _title = title;
        _series.Clear();
        for (int i = 0; i < Math.Min(4, series.Count); i++) _series.Add(series[i]);
        QueueRedraw();
    }

    public override void _Draw()
    {
        Rect2 full = new(Vector2.Zero, Size);
        DrawRect(full, new Color("#12171E"));
        DrawRect(full, new Color("#34414F"), filled: false, width: 1.0f);

        Font font = ThemeDB.FallbackFont;
        DrawString(font, new Vector2(10, 16), _title, HorizontalAlignment.Left, -1, 11, new Color("#DCE5EE"));

        Rect2 plot = new(new Vector2(44, 26), new Vector2(MathF.Max(80, Size.X - 58), MathF.Max(60, Size.Y - 56)));
        DrawRect(plot, new Color("#0D1218"));

        // Horizontal reference gridlines (0%, 25%, 50%, 75%, 100%)
        for (int g = 0; g <= 4; g++)
        {
            float frac = g / 4.0f;
            float y = plot.End.Y - frac * plot.Size.Y;
            DrawLine(new Vector2(plot.Position.X, y), new Vector2(plot.End.X, y), new Color(0.26f, 0.33f, 0.40f, 0.40f), 1.0f);
            DrawString(font, new Vector2(4, y + 4), $"{frac * 100:F0}%", HorizontalAlignment.Left, 36, 9, new Color("#8598A8"));
        }

        if (_series.Count == 0)
        {
            DrawString(font, plot.Position + new Vector2(12, plot.Size.Y * 0.5f), "Inicie o Modo Teste ISC / M4 para coletar tendências.", HorizontalAlignment.Left, -1, 11, new Color("#8598A8"));
            return;
        }

        // Draw series
        float legendX = 10.0f;
        float legendY = Size.Y - 10.0f;
        for (int s = 0; s < _series.Count; s++)
        {
            TrendSeries sr = _series[s];
            IReadOnlyList<TrendSamplePoint> pts = sr.Points;
            double lastVal = pts.Count > 0 ? pts[^1].Value : 0.0;

            if (pts.Count >= 2)
            {
                double tMin = pts[0].SimTimeSec;
                double tMax = Math.Max(tMin + 1.0, pts[^1].SimTimeSec);
                double vMin = sr.MinVal;
                double vSpan = Math.Max(1e-6, sr.MaxVal - sr.MinVal);

                Vector2 prev = Vector2.Zero;
                for (int i = 0; i < pts.Count; i++)
                {
                    float nx = (float)((pts[i].SimTimeSec - tMin) / (tMax - tMin));
                    float ny = (float)Math.Clamp((pts[i].Value - vMin) / vSpan, 0.0, 1.0);
                    Vector2 cur = new(plot.Position.X + nx * plot.Size.X, plot.End.Y - ny * plot.Size.Y);
                    if (i > 0) DrawLine(prev, cur, sr.LineColor, 2.0f, true);
                    prev = cur;
                }
            }

            // Legend pill at bottom
            DrawRect(new Rect2(new Vector2(legendX, legendY - 8), new Vector2(10, 4)), sr.LineColor);
            string legText = $"{sr.Label}: {lastVal.ToString("F1", CultureInfo.InvariantCulture)} {sr.Unit}";
            DrawString(font, new Vector2(legendX + 14, legendY), legText, HorizontalAlignment.Left, -1, 10, new Color("#CEDAE4"));
            legendX += MathF.Max(118.0f, legText.Length * 6.2f + 22.0f);
        }
    }
}
