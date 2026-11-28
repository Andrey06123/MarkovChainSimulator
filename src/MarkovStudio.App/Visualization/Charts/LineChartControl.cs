using System.Drawing.Drawing2D;
using System.Globalization;

namespace MarkovStudio.Visualization.Charts;

/// <summary>One line of a <see cref="LineChartControl"/>.</summary>
/// <param name="Name">Legend / tooltip name.</param>
/// <param name="Color">Line colour (from <see cref="ChartPalette"/>).</param>
/// <param name="Values">Y value for each x = 0, 1, …, Count − 1.</param>
/// <param name="IsDashed">Dashed lines mark reference series (e.g. a stationary level).</param>
internal sealed record LineSeries(string Name, Color Color, IReadOnlyList<double> Values, bool IsDashed = false);

/// <summary>
/// GDI+ line chart for values indexed by step (x = 0 … N − 1), e.g. π(n) per state.
/// </summary>
/// <remarks>
/// Anatomy: legend above the plot, recessive horizontal grid lines, 2 px lines, ≥ 8 px markers with a
/// surface ring when there are few points, direct end labels when there are at most four series,
/// and a hover crosshair with a tooltip listing every series at the hovered step.
/// </remarks>
internal sealed class LineChartControl : Control
{
    private const int MaxDirectLabels = 4;
    private const int MarkerThreshold = 30;

    private IReadOnlyList<LineSeries> _series = [];
    private int _pointCount;
    private int? _hoverIndex;
    private Rectangle _plot;

    private readonly Font _font = new("Segoe UI", 8.75f);
    private readonly Font _boldFont = new("Segoe UI Semibold", 8.75f);

    public LineChartControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ChartPalette.Surface;
    }

    /// <summary>Title of the x axis (e.g. "Step n").</summary>
    public string XAxisTitle { get; set; } = "Step";

    /// <summary>Title of the y axis (e.g. "Probability").</summary>
    public string YAxisTitle { get; set; } = "Value";

    /// <summary>Fixed y maximum; null scales automatically to the data.</summary>
    public double? FixedYMax { get; set; } = 1.0;

    /// <summary>Label of the x value in the tooltip title, e.g. "n = {0}".</summary>
    public string HoverTitleFormat { get; set; } = "Step {0}";

    /// <summary>Message drawn when there is no data.</summary>
    public string EmptyMessage { get; set; } = "No data";

    /// <summary>Replaces the data. All series must have the same number of values.</summary>
    public void SetData(IReadOnlyList<LineSeries> series)
    {
        _series = series ?? [];
        _pointCount = _series.Count == 0 ? 0 : _series.Max(s => s.Values.Count);
        if (_hoverIndex >= _pointCount) _hoverIndex = null;
        Invalidate();
    }

    // ================================================================== painting

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (_pointCount == 0)
        {
            TextRenderer.DrawText(g, EmptyMessage, _font, ClientRectangle, ChartPalette.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }

        bool directLabels = _series.Count <= MaxDirectLabels;
        int legendHeight = ChartMath.MeasureLegend(_font, ClientSize.Width - 70, _series.Select(s => s.Name).ToList());
        int rightMargin = directLabels ? Math.Min(140, 16 + _series.Max(s => TextRenderer.MeasureText(s.Name, _font).Width)) : 16;
        _plot = Rectangle.FromLTRB(56, 14 + legendHeight + 8, Math.Max(80, ClientSize.Width - rightMargin), Math.Max(60, ClientSize.Height - 44));
        if (_plot.Width < 40 || _plot.Height < 40) return;

        ChartMath.DrawLegend(g, _font, new Rectangle(56, 10, ClientSize.Width - 70, legendHeight),
            _series.Select(s => (s.Name, s.Color, s.IsDashed)).ToList());

        double yMax = FixedYMax ?? ChartMath.NiceCeiling(_series.SelectMany(s => s.Values).Where(double.IsFinite).DefaultIfEmpty(1).Max());
        DrawAxes(g, yMax);

        foreach (var series in _series)
            DrawSeries(g, series, yMax);

        if (directLabels)
            DrawDirectLabels(g, yMax);

        if (_hoverIndex is int hover)
            DrawHover(g, hover, yMax);
    }

    private float X(int index) => _pointCount <= 1
        ? _plot.Left + _plot.Width / 2f
        : _plot.Left + _plot.Width * index / (float)(_pointCount - 1);

    private float Y(double value, double yMax)
        => _plot.Bottom - (float)(Math.Clamp(value, 0, yMax) / yMax) * _plot.Height;

    private void DrawAxes(Graphics g, double yMax)
    {
        using var gridPen = new Pen(ChartPalette.GridLine, 1f);
        foreach (double tick in ChartMath.NiceTicks(0, yMax, 5))
        {
            float y = Y(tick, yMax);
            g.DrawLine(gridPen, _plot.Left, y, _plot.Right, y);
            string text = ChartMath.FormatTick(tick);
            var size = TextRenderer.MeasureText(text, _font);
            TextRenderer.DrawText(g, text, _font, new Point(_plot.Left - size.Width - 4, (int)(y - size.Height / 2f)), ChartPalette.TextMuted);
        }

        using var axisPen = new Pen(ChartPalette.Axis, 1f);
        g.DrawLine(axisPen, _plot.Left, _plot.Bottom, _plot.Right, _plot.Bottom);

        int targetTicks = Math.Max(2, _plot.Width / 70);
        foreach (int tick in ChartMath.IntegerTicks(_pointCount - 1, targetTicks))
        {
            float x = X(tick);
            g.DrawLine(axisPen, x, _plot.Bottom, x, _plot.Bottom + 4);
            string text = tick.ToString(CultureInfo.InvariantCulture);
            var size = TextRenderer.MeasureText(text, _font);
            TextRenderer.DrawText(g, text, _font, new Point((int)(x - size.Width / 2f), _plot.Bottom + 6), ChartPalette.TextMuted);
        }

        var xTitle = TextRenderer.MeasureText(XAxisTitle, _font);
        TextRenderer.DrawText(g, XAxisTitle, _font, new Point(_plot.Left + (_plot.Width - xTitle.Width) / 2, _plot.Bottom + 22), ChartPalette.TextSecondary);

        // Rotated y-axis title
        var state = g.Save();
        g.TranslateTransform(12, _plot.Top + _plot.Height / 2f);
        g.RotateTransform(-90);
        using var brush = new SolidBrush(ChartPalette.TextSecondary);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(YAxisTitle, _font, brush, 0, 0, format);
        g.Restore(state);
    }

    private void DrawSeries(Graphics g, LineSeries series, double yMax)
    {
        int count = series.Values.Count;
        if (count == 0) return;

        var points = new PointF[count];
        for (int i = 0; i < count; i++)
            points[i] = new PointF(X(i), Y(series.Values[i], yMax));

        using var pen = new Pen(series.Color, 2f) { LineJoin = LineJoin.Round, DashStyle = series.IsDashed ? DashStyle.Dash : DashStyle.Solid };
        if (count > 1)
            g.DrawLines(pen, points);

        if (count <= MarkerThreshold && !series.IsDashed)
        {
            using var fill = new SolidBrush(series.Color);
            using var ring = new Pen(ChartPalette.Surface, 2f);
            foreach (var p in points)
            {
                var marker = new RectangleF(p.X - 4, p.Y - 4, 8, 8);
                g.FillEllipse(fill, marker);
                g.DrawEllipse(ring, marker);
            }
        }
    }

    /// <summary>Series names at the right end of each line, nudged apart vertically so they never overlap.</summary>
    private void DrawDirectLabels(Graphics g, double yMax)
    {
        int lineHeight = _font.Height;
        var labels = _series
            .Where(s => s.Values.Count > 0)
            .Select(s => (s.Name, Y: Y(s.Values[^1], yMax) - lineHeight / 2f))
            .OrderBy(l => l.Y)
            .ToList();

        for (int i = 1; i < labels.Count; i++)
            if (labels[i].Y < labels[i - 1].Y + lineHeight)
                labels[i] = (labels[i].Name, labels[i - 1].Y + lineHeight);

        foreach (var (name, y) in labels)
            TextRenderer.DrawText(g, name, _font, new Point(_plot.Right + 6, (int)y), ChartPalette.TextSecondary);
    }

    private void DrawHover(Graphics g, int index, double yMax)
    {
        float x = X(index);
        using (var pen = new Pen(ChartPalette.Crosshair, 1f) { DashStyle = DashStyle.Dot })
            g.DrawLine(pen, x, _plot.Top, x, _plot.Bottom);

        foreach (var series in _series.Where(s => index < s.Values.Count))
        {
            float y = Y(series.Values[index], yMax);
            using var fill = new SolidBrush(series.Color);
            using var ring = new Pen(ChartPalette.Surface, 2f);
            g.FillEllipse(fill, x - 4.5f, y - 4.5f, 9, 9);
            g.DrawEllipse(ring, x - 4.5f, y - 4.5f, 9, 9);
        }

        var rows = _series
            .Where(s => index < s.Values.Count)
            .OrderByDescending(s => s.Values[index])
            .Select(s => (s.Color, s.Name, s.Values[index].ToString("0.0000", CultureInfo.InvariantCulture)))
            .ToList();
        ChartMath.DrawTooltip(g, _font, _boldFont, ClientRectangle, new Point((int)x, _plot.Top + _plot.Height / 3),
            string.Format(CultureInfo.InvariantCulture, HoverTitleFormat, index), rows);
    }

    // ================================================================== hover

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int? index = null;
        if (_pointCount > 0 && _plot.Width > 0 && e.X >= _plot.Left - 10 && e.X <= _plot.Right + 10 && e.Y >= _plot.Top && e.Y <= _plot.Bottom)
        {
            index = _pointCount == 1 ? 0 : (int)Math.Round((e.X - _plot.Left) / (double)_plot.Width * (_pointCount - 1));
            index = Math.Clamp(index.Value, 0, _pointCount - 1);
        }
        if (index != _hoverIndex)
        {
            _hoverIndex = index;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverIndex is not null)
        {
            _hoverIndex = null;
            Invalidate();
        }
    }

    /// <summary>Shows the hover crosshair at a given index (used by tests and keyboard navigation).</summary>
    public void ShowHover(int? index)
    {
        _hoverIndex = index is null ? null : Math.Clamp(index.Value, 0, Math.Max(0, _pointCount - 1));
        Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _font.Dispose();
            _boldFont.Dispose();
        }
        base.Dispose(disposing);
    }
}
