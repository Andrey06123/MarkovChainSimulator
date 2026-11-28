using System.Drawing.Drawing2D;
using System.Globalization;

namespace MarkovStudio.Visualization.Charts;

/// <summary>Axis-scaling and small drawing helpers shared by the chart controls.</summary>
internal static class ChartMath
{
    /// <summary>
    /// "Nice" tick values covering [<paramref name="min"/>, <paramref name="max"/>] with roughly
    /// <paramref name="targetCount"/> ticks, using steps of 1, 2, 2.5 or 5 × 10ᵏ.
    /// </summary>
    public static double[] NiceTicks(double min, double max, int targetCount = 5)
    {
        if (!(max > min)) max = min + 1;
        double rawStep = (max - min) / Math.Max(1, targetCount);
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(rawStep)));
        double step = new[] { 1, 2, 2.5, 5, 10 }.Select(f => f * magnitude).First(s => s >= rawStep);

        double first = Math.Ceiling(min / step - 1e-9) * step;
        var ticks = new List<double>();
        for (double t = first; t <= max + step * 1e-9; t += step)
        {
            double rounded = Math.Round(t, 12);
            ticks.Add(rounded == 0 ? 0.0 : rounded); // avoid "-0"
        }
        return [.. ticks];
    }

    /// <summary>Smallest "nice" upper bound ≥ <paramref name="value"/> (used for auto-scaled y axes).</summary>
    public static double NiceCeiling(double value)
    {
        if (!(value > 0)) return 1;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
        return new[] { 1, 1.2, 1.5, 2, 2.5, 3, 4, 5, 6, 8, 10 }.Select(f => f * magnitude).First(s => s >= value - 1e-12);
    }

    /// <summary>Evenly spaced integer ticks (step 1, 2 or 5 × 10ᵏ) for a step axis 0 … <paramref name="lastIndex"/>.</summary>
    public static int[] IntegerTicks(int lastIndex, int targetCount)
    {
        if (lastIndex <= 0) return [0];
        double rawStep = lastIndex / (double)Math.Max(1, targetCount);

        // Smallest step of the form 1, 2 or 5 × 10ᵏ (k ≥ 0) that is at least rawStep.
        long step = 1;
        for (long magnitude = 1; ; magnitude *= 10)
        {
            long? candidate = new[] { 1L, 2L, 5L }.Select(f => f * magnitude).Cast<long?>().FirstOrDefault(s => s >= rawStep);
            if (candidate is long found)
            {
                step = found;
                break;
            }
        }

        var ticks = new List<int>();
        for (long t = 0; t <= lastIndex; t += step)
            ticks.Add((int)t);
        return [.. ticks];
    }

    /// <summary>Formats an axis value without trailing zeros.</summary>
    public static string FormatTick(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>A bar whose data end (top) has rounded corners and whose base stays square on the baseline.</summary>
    public static GraphicsPath TopRoundedBar(RectangleF rect, float radius)
    {
        radius = Math.Min(radius, Math.Min(rect.Width / 2, rect.Height));
        var path = new GraphicsPath();
        if (radius <= 0.5f)
        {
            path.AddRectangle(rect);
            return path;
        }
        float d = radius * 2;
        path.AddLine(rect.Left, rect.Bottom, rect.Left, rect.Top + radius);
        path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
        path.AddLine(rect.Right, rect.Top + radius, rect.Right, rect.Bottom);
        path.CloseFigure();
        return path;
    }

    /// <summary>Rounded rectangle path (tooltips).</summary>
    public static GraphicsPath RoundedRectangle(RectangleF rect, float radius)
    {
        float d = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Draws a tooltip box with a title and rows of (swatch colour, label, value) at <paramref name="anchor"/>.</summary>
    public static void DrawTooltip(Graphics g, Font font, Font boldFont, Rectangle bounds, Point anchor,
        string title, IReadOnlyList<(Color Swatch, string Label, string Value)> rows)
    {
        const int padding = 8, swatch = 10, rowGap = 3;
        int lineHeight = font.Height + rowGap;
        int labelWidth = rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Label, font).Width);
        int valueWidth = rows.Count == 0 ? 0 : rows.Max(r => TextRenderer.MeasureText(r.Value, boldFont).Width);
        int width = Math.Max(TextRenderer.MeasureText(title, boldFont).Width, swatch + 6 + labelWidth + 12 + valueWidth) + 2 * padding;
        int height = padding * 2 + boldFont.Height + rowGap + rows.Count * lineHeight;

        // Prefer right of the anchor; flip left / clamp so the box stays inside the control.
        int x = anchor.X + 14;
        if (x + width > bounds.Right - 4) x = anchor.X - 14 - width;
        x = Math.Max(bounds.Left + 4, x);
        int y = Math.Clamp(anchor.Y - height / 2, bounds.Top + 4, Math.Max(bounds.Top + 4, bounds.Bottom - height - 4));
        var box = new Rectangle(x, y, width, height);

        using (var path = RoundedRectangle(box, 6))
        {
            using var shadow = new SolidBrush(Color.FromArgb(30, 0, 0, 0));
            g.TranslateTransform(0, 2);
            g.FillPath(shadow, path);
            g.TranslateTransform(0, -2);
            using var fill = new SolidBrush(Color.White);
            g.FillPath(fill, path);
            using var border = new Pen(ChartPalette.Axis);
            g.DrawPath(border, path);
        }

        TextRenderer.DrawText(g, title, boldFont, new Point(x + padding, y + padding), ChartPalette.TextPrimary);
        int rowY = y + padding + boldFont.Height + rowGap;
        foreach (var (color, label, value) in rows)
        {
            using (var brush = new SolidBrush(color))
                g.FillRectangle(brush, x + padding, rowY + (font.Height - swatch) / 2, swatch, swatch);
            TextRenderer.DrawText(g, label, font, new Point(x + padding + swatch + 6, rowY), ChartPalette.TextSecondary);
            var valueSize = TextRenderer.MeasureText(value, boldFont);
            TextRenderer.DrawText(g, value, boldFont, new Point(x + width - padding - valueSize.Width, rowY), ChartPalette.TextPrimary);
            rowY += lineHeight;
        }
    }

    /// <summary>
    /// Draws a horizontal legend (swatch + name per series), wrapping onto extra rows as needed.
    /// Returns the height used.
    /// </summary>
    public static int DrawLegend(Graphics g, Font font, Rectangle area, IReadOnlyList<(string Name, Color Color, bool IsDashed)> items)
    {
        const int swatchWidth = 16, gap = 18;
        int x = area.Left, y = area.Top, lineHeight = font.Height + 6;
        foreach (var (name, color, dashed) in items)
        {
            int itemWidth = swatchWidth + 6 + TextRenderer.MeasureText(name, font).Width;
            if (x > area.Left && x + itemWidth > area.Right)
            {
                x = area.Left;
                y += lineHeight;
            }

            int midY = y + font.Height / 2;
            using (var pen = new Pen(color, 3f) { DashStyle = dashed ? DashStyle.Dash : DashStyle.Solid })
                g.DrawLine(pen, x, midY, x + swatchWidth, midY);
            TextRenderer.DrawText(g, name, font, new Point(x + swatchWidth + 6, y), ChartPalette.TextSecondary);
            x += itemWidth + gap;
        }
        return items.Count == 0 ? 0 : y - area.Top + lineHeight;
    }

    /// <summary>Measures the height <see cref="DrawLegend"/> would use, without drawing.</summary>
    public static int MeasureLegend(Font font, int width, IReadOnlyList<string> names)
    {
        const int swatchWidth = 16, gap = 18;
        int x = 0, rows = names.Count == 0 ? 0 : 1;
        foreach (string name in names)
        {
            int itemWidth = swatchWidth + 6 + TextRenderer.MeasureText(name, font).Width;
            if (x > 0 && x + itemWidth > width)
            {
                x = 0;
                rows++;
            }
            x += itemWidth + gap;
        }
        return rows * (font.Height + 6);
    }
}
