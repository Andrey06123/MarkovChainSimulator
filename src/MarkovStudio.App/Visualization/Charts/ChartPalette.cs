namespace MarkovStudio.Visualization.Charts;

/// <summary>
/// Colours shared by all charts.
/// </summary>
/// <remarks>
/// The categorical slots are a validated colour-blind-safe palette (adjacent pairs ΔE ≥ 8 under
/// simulated colour-vision deficiency). Rules followed by every chart:
/// <list type="bullet">
///   <item><description>Colours are assigned to <i>entities</i> (states) in a fixed order and are never cycled;
///   charts with more than <see cref="MaxSeries"/> series fold the rest into an "Other" series.</description></item>
///   <item><description>Text uses ink colours, never series colours; a colour swatch beside the text carries identity.</description></item>
/// </list>
/// </remarks>
internal static class ChartPalette
{
    private static readonly Color[] Categorical =
    [
        ColorTranslator.FromHtml("#2a78d6"), // blue
        ColorTranslator.FromHtml("#eb6834"), // orange
        ColorTranslator.FromHtml("#1baf7a"), // aqua
        ColorTranslator.FromHtml("#eda100"), // yellow
        ColorTranslator.FromHtml("#e87ba4"), // magenta
        ColorTranslator.FromHtml("#008300"), // green
        ColorTranslator.FromHtml("#6250d6"), // violet
        ColorTranslator.FromHtml("#e34948"), // red
    ];

    /// <summary>Maximum number of distinctly coloured series.</summary>
    public static int MaxSeries => Categorical.Length;

    /// <summary>Neutral colour for the folded "Other" series.</summary>
    public static readonly Color Other = ColorTranslator.FromHtml("#9a9890");

    public static readonly Color Surface = ColorTranslator.FromHtml("#fcfcfb");
    public static readonly Color TextPrimary = ColorTranslator.FromHtml("#0b0b0b");
    public static readonly Color TextSecondary = ColorTranslator.FromHtml("#52514e");
    public static readonly Color TextMuted = ColorTranslator.FromHtml("#8a8984");
    public static readonly Color GridLine = ColorTranslator.FromHtml("#ebeae6");
    public static readonly Color Axis = ColorTranslator.FromHtml("#c9c8c2");
    public static readonly Color Crosshair = ColorTranslator.FromHtml("#9a9890");

    /// <summary>Colour of categorical slot <paramref name="slot"/> (0-based, must be below <see cref="MaxSeries"/>).</summary>
    public static Color Slot(int slot)
    {
        if ((uint)slot >= (uint)Categorical.Length)
            throw new ArgumentOutOfRangeException(nameof(slot), slot, "Fold extra series into “Other” instead of cycling colours.");
        return Categorical[slot];
    }
}
