using System.Drawing.Drawing2D;
using System.Globalization;

namespace MarkovStudio.Visualization.Charts;

/// <summary>One series of a grouped bar chart.</summary>
/// <param name="Name">Legend / tooltip name.</param>
/// <param name="Color">Bar colour (from <see cref="ChartPalette"/>).</param>
/// <param name="Values">One value per category.</param>
/// <param name="Ranges">Optional interval per category, drawn as a whisker on the bar (e.g. a 95 % range).</param>
internal sealed record BarSeries(string Name, Color Color, IReadOnlyList<double> Values, IReadOnlyList<(double Low, double High)?>? Ranges = null);

/// <summary>
/// GDI+ grouped bar chart (one group per category, one bar per series), used to compare observed
/// and theoretical frequencies.
/// </summary>
/// <remarks>
/// Anatomy: legend above the plot, recessive grid, bars with 4 px rounded data ends anchored square
/// on the baseline and a 2 px gap between neighbours, optional whiskers, and a per-category hover
/// band with a tooltip listing every series.
/// </remarks>
internal sealed class BarChartControl : Control
{
    private const float BarGap = 2f;
    private const float MaxBarWidth = 44f;

    private IReadOnlyList<string> _categories = [];
    private IReadOnlyList<BarSeries> _series = [];
    private int? _hoverCategory;
    private Rectangle _plot;

    private readonly Font _font = new("Segoe UI", 8.75f);
    private readonly Font _boldFont = new("Segoe UI Semibold", 8.75f);

    public BarChartControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = ChartPalette.Surface;
    }

    /// <summary>Title of the value axis.</summary>
    public string YAxisTitle { get; set; } = "Value";

    /// <summary>Legend text for whiskers; null hides the legend entry.</summary>
    public string? RangeLegend { get; set; }

    /// <summary>Message drawn when there is no data.</summary>
    public string EmptyMessage { get; set; } = "No data";

    /// <summary>Replaces the data.</summary>
    public void SetData(IReadOnlyList<string> categories, IReadOnlyList<BarSeries> series)
    {
        _categories = categories ?? [];
        _series = series ?? [];
        _hoverCategory = null;
        Invalidate();
    }

    /// <summary>Shows the hover band at a category (used by tests).</summary>
    public void ShowHover(int? category)
    {
        _hoverCategory = category;
        Invalidate();
    }

    // ================================================================== painting

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;

        if (_categories.Count == 0 || _series.Count == 0)
        {
            TextRenderer.DrawText(g, EmptyMessage, _font, ClientRectangle, ChartPalette.TextMuted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
            return;
        }

        var legendItems = _series.Select(s => (s.Name, s.Color, false)).ToList();
        if (RangeLegend is not null && _series.Any(s => s.Ranges is not null))
            legendItems.Add((RangeLegend, ChartPalette.TextPrimary, false));

        int legendHeight = ChartMath.MeasureLegend(_font, ClientSize.Width - 70, legendItems.Select(i => i.Name).ToList());
        _plot = Rectangle.FromLTRB(56, 14 + legendHeight + 8, ClientSize.Width - 16, ClientSize.Height - 34);
        if (_plot.Width < 40 || _plot.Height < 40) return;

        ChartMath.DrawLegend(g, _font, new Rectangle(56, 10, ClientSize.Width - 70, legendHeight), legendItems);

        double dataMax = _series.SelectMany(s => s.Values.Concat(s.Ranges?.Where(r => r is not null).Select(r => r!.Value.High) ?? []))
            .Where(double.IsFinite).DefaultIfEmpty(0).Max();
        double yMax = ChartMath.NiceCeiling(Math.Max(dataMax * 1.08, 1e-6));
        if (dataMax <= 1 && yMax > 1) yMax = 1; // probabilities never need an axis above 1

        DrawGridAndAxis(g, yMax);

        float groupWidth = _plot.Width / (float)_categories.Count;
        if (_hoverCategory is int hover && hover < _categories.Count)
        {
            using var band = new SolidBrush(Color.FromArgb(14, 0, 0, 0));
            g.FillRectangle(band, _plot.Left + hover * groupWidth, _plot.Top, groupWidth, _plot.Height);
        }

        float barWidth = Math.Min(MaxBarWidth, (groupWidth * 0.72f - BarGap * (_series.Count - 1)) / _series.Count);
        for (int c = 0; c < _categories.Count; c++)
        {
            float groupLeft = _plot.Left + c * groupWidth + (groupWidth - (barWidth * _series.Count + BarGap * (_series.Count - 1))) / 2;
            for (int s = 0; s < _series.Count; s++)
            {
                float x = groupLeft + s * (barWidth + BarGap);
                DrawBar(g, _series[s], c, x, barWidth, yMax);
            }
            DrawCategoryLabel(g, _categories[c], _plot.Left + c * groupWidth, groupWidth);
        }

        if (_hoverCategory is int index && index < _categories.Count)
            DrawTooltip(g, index, groupWidth);
    }

    private float Y(double value, double yMax) => _plot.Bottom - (float)(Math.Clamp(value, 0, yMax) / yMax) * _plot.Height;

    private void DrawGridAndAxis(Graphics g, double yMax)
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

        var state = g.Save();
        g.TranslateTransform(12, _plot.Top + _plot.Height / 2f);
        g.RotateTransform(-90);
        using var brush = new SolidBrush(ChartPalette.TextSecondary);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(YAxisTitle, _font, brush, 0, 0, format);
        g.Restore(state);
    }

    private void DrawBar(Graphics g, BarSeries series, int category, float x, float width, double yMax)
    {
        double value = series.Values[category];
        float top = Y(value, yMax);
        if (_plot.Bottom - top >= 0.5f)
        {
            using var path = ChartMath.TopRoundedBar(new RectangleF(x, top, width, _plot.Bottom - top), 4f);
            using var fill = new SolidBrush(series.Color);
            g.FillPath(fill, path);
        }

        if (series.Ranges?[category] is (double low, double high))
        {
            float center = x + width / 2, cap = Math.Max(4f, width * 0.28f);
            float yLow = Y(low, yMax), yHigh = Y(high, yMax);
            using var pen = new Pen(ChartPalette.TextPrimary, 1.5f);
            g.DrawLine(pen, center, yLow, center, yHigh);
            g.DrawLine(pen, center - cap, yLow, center + cap, yLow);
            g.DrawLine(pen, center - cap, yHigh, center + cap, yHigh);
        }
    }

    private void DrawCategoryLabel(Graphics g, string text, float left, float width)
    {
        var bounds = new Rectangle((int)left + 2, _plot.Bottom + 6, Math.Max(10, (int)width - 4), _font.Height + 2);
        TextRenderer.DrawText(g, text, _font, bounds, ChartPalette.TextSecondary,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
    }

    private void DrawTooltip(Graphics g, int category, float groupWidth)
    {
        var rows = new List<(Color, string, string)>();
        foreach (var series in _series)
        {
            rows.Add((series.Color, series.Name, series.Values[category].ToString("0.0000", CultureInfo.InvariantCulture)));
            if (series.Ranges?[category] is (double low, double high))
                rows.Add((ChartPalette.TextPrimary, RangeLegend ?? "Range",
                    string.Create(CultureInfo.InvariantCulture, $"{low:0.0000} – {high:0.0000}")));
        }

        var anchor = new Point((int)(_plot.Left + (category + 0.5f) * groupWidth), _plot.Top + _plot.Height / 3);
        ChartMath.DrawTooltip(g, _font, _boldFont, ClientRectangle, anchor, _categories[category], rows);
    }

    // ================================================================== hover

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        int? category = null;
        if (_categories.Count > 0 && _plot.Contains(e.Location))
            category = Math.Clamp((int)((e.X - _plot.Left) / (_plot.Width / (float)_categories.Count)), 0, _categories.Count - 1);
        if (category != _hoverCategory)
        {
            _hoverCategory = category;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        if (_hoverCategory is not null)
        {
            _hoverCategory = null;
            Invalidate();
        }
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
