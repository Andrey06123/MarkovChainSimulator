using System.Globalization;
using MarkovStudio.Analysis;

namespace MarkovStudio.UI.Analysis;

/// <summary>Implemented by each analysis sub-panel; receives a fresh analyzer after every valid edit.</summary>
internal interface IAnalysisPanel
{
    /// <summary>Shows results for <paramref name="analyzer"/>, or clears the panel when it is null (invalid chain).</summary>
    void ShowAnalysis(MarkovChainAnalyzer? analyzer);
}

/// <summary>A label that wraps its text and grows vertically to fit it (for explanations).</summary>
internal sealed class WrappingLabel : Label
{
    public WrappingLabel()
    {
        AutoSize = false;
        Dock = DockStyle.Top;
        Padding = new Padding(12, 8, 12, 8);
        ForeColor = Theme.HeaderFore;
        BackColor = Theme.Surface;
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        FitHeight();
    }

    protected override void OnSizeChanged(EventArgs e)
    {
        base.OnSizeChanged(e);
        FitHeight();
    }

    // The font is usually inherited from the parent only after the text was set, so re-measure then too.
    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        FitHeight();
    }

    protected override void OnParentChanged(EventArgs e)
    {
        base.OnParentChanged(e);
        FitHeight();
    }

    private void FitHeight()
    {
        int width = Math.Max(50, Width - Padding.Horizontal);
        var size = TextRenderer.MeasureText(Text, Font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl);
        // Small slack: Label's own text layout can need a few pixels more than MeasureText reports.
        int height = string.IsNullOrEmpty(Text) ? 0 : size.Height + Padding.Vertical + Font.Height / 2;
        if (Height != height) Height = height;
    }
}

/// <summary>Shared formatting and table helpers for the analysis panels.</summary>
internal static class AnalysisUi
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // Sequential (single-hue) ramp for heatmaps: light → dark blue.
    private static readonly Color HeatLow = ColorTranslator.FromHtml("#f3f7fd");
    private static readonly Color HeatHigh = ColorTranslator.FromHtml("#2a78d6");

    /// <summary>Formats a probability or expectation; ∞ for infinity.</summary>
    public static string Number(double value, string format = "0.######")
        => double.IsPositiveInfinity(value) ? "∞" : double.IsNaN(value) ? "—" : value.ToString(format, Invariant);

    /// <summary>Writes an exponent with Unicode superscript digits, e.g. 12 → "¹²".</summary>
    public static string Superscript(int value)
    {
        const string digits = "⁰¹²³⁴⁵⁶⁷⁸⁹";
        return new string(value.ToString(Invariant).Select(ch => digits[ch - '0']).ToArray());
    }

    /// <summary>"{A, B}" or the single state's name.</summary>
    public static string ClassLabel(CommunicatingClass c, IReadOnlyList<string> names)
        => c.States.Count == 1 ? names[c.States[0]] : "{" + string.Join(", ", c.States.Select(s => names[s])) + "}";

    /// <summary>A read-only, styled grid.</summary>
    public static DataGridView CreateGrid(bool rowHeaders)
    {
        var grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true };
        Theme.StyleGrid(grid);
        grid.RowHeadersVisible = rowHeaders;
        grid.RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.AutoSizeToAllHeaders;
        grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
        return grid;
    }

    /// <summary>Replaces the grid's columns with the given headers (all right-aligned numbers except the first if requested).</summary>
    public static void SetColumns(DataGridView grid, IReadOnlyList<string> headers, bool firstIsText = false, int minWidth = 72)
    {
        grid.Rows.Clear();
        grid.Columns.Clear();
        for (int i = 0; i < headers.Count; i++)
        {
            bool text = firstIsText && i == 0;
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = headers[i],
                SortMode = DataGridViewColumnSortMode.NotSortable,
                MinimumWidth = minWidth,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = text ? DataGridViewContentAlignment.MiddleLeft : DataGridViewContentAlignment.MiddleRight,
                    Font = text ? Theme.UiBoldFont : Theme.NumberFont,
                },
            });
        }
    }

    /// <summary>
    /// Fills a matrix-shaped grid. With <paramref name="heatmap"/> each cell is shaded on a single-hue
    /// ramp by value / <paramref name="heatMax"/> (the text switches to white on dark cells).
    /// </summary>
    public static void FillMatrix(DataGridView grid, IReadOnlyList<string> rowLabels, IReadOnlyList<string> columnLabels,
        Func<int, int, double> value, bool heatmap, double heatMax = 1.0)
    {
        SetColumns(grid, columnLabels);
        if (rowLabels.Count == 0) return;
        grid.Rows.Add(rowLabels.Count);
        for (int r = 0; r < rowLabels.Count; r++)
        {
            grid.Rows[r].HeaderCell.Value = rowLabels[r];
            for (int c = 0; c < columnLabels.Count; c++)
            {
                double v = value(r, c);
                var cell = grid[c, r];
                cell.Value = Number(v, "0.####");
                if (!heatmap) continue;

                double t = heatMax > 0 && double.IsFinite(v) ? Math.Clamp(v / heatMax, 0, 1) : 0;
                cell.Style.BackColor = Lerp(HeatLow, HeatHigh, t);
                cell.Style.ForeColor = t > 0.55 ? Color.White : (v == 0 ? Theme.ZeroText : SystemColors.ControlText);
                cell.Style.SelectionBackColor = Lerp(HeatLow, HeatHigh, Math.Min(1, t + 0.15));
                cell.Style.SelectionForeColor = t > 0.45 ? Color.White : Color.Black;
            }
        }
    }

    private static Color Lerp(Color a, Color b, double t) => Color.FromArgb(
        (int)Math.Round(a.R + (b.R - a.R) * t),
        (int)Math.Round(a.G + (b.G - a.G) * t),
        (int)Math.Round(a.B + (b.B - a.B) * t));

    /// <summary>A small caption above a table.</summary>
    public static Label CreateCaption(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Top,
        Height = 28,
        Font = Theme.UiBoldFont,
        ForeColor = Theme.HeaderFore,
        TextAlign = ContentAlignment.BottomLeft,
        Padding = new Padding(10, 0, 0, 2),
    };
}
