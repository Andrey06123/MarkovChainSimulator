using System.Globalization;

namespace MarkovStudio.Visualization;

/// <summary>
/// Colours and fonts used by <see cref="MarkovGraphControl"/>. Kept separate from the renderer so
/// the look can be adjusted (or themed later) without touching drawing code.
/// </summary>
public sealed class GraphStyle : IDisposable
{
    public Color Background { get; init; } = Color.FromArgb(248, 249, 251);
    public Color GridDot { get; init; } = Color.FromArgb(222, 226, 232);

    public Color NodeFillTop { get; init; } = Color.White;
    public Color NodeFillBottom { get; init; } = Color.FromArgb(241, 245, 249);
    public Color NodeBorder { get; init; } = Color.FromArgb(100, 116, 139);
    public Color NodeText { get; init; } = Color.FromArgb(30, 41, 59);
    public Color NodeSubText { get; init; } = Color.FromArgb(100, 116, 139);
    public Color NodeShadow { get; init; } = Color.FromArgb(28, 15, 23, 42);

    public Color SelectedFillTop { get; init; } = Color.FromArgb(239, 246, 255);
    public Color SelectedFillBottom { get; init; } = Color.FromArgb(219, 234, 254);
    public Color HoverBorder { get; init; } = Color.FromArgb(59, 130, 246);

    /// <summary>Colour of edges and of the selected node border; outgoing edges of the selection.</summary>
    public Color Accent { get; init; } = Color.FromArgb(37, 99, 235);

    /// <summary>Colour of edges entering the selected node.</summary>
    public Color Incoming { get; init; } = Color.FromArgb(234, 88, 12);

    public Color Edge { get; init; } = Color.FromArgb(71, 85, 105);
    public Color LabelBackground { get; init; } = Color.FromArgb(240, 255, 255, 255);
    public Color HintText { get; init; } = Color.FromArgb(148, 163, 184);

    /// <summary>Fonts are sized in world pixels so they scale with zoom.</summary>
    public Font NodeFont { get; } = new("Segoe UI Semibold", 13f, GraphicsUnit.Pixel);
    public Font NodeSmallFont { get; } = new("Segoe UI", 10.5f, GraphicsUnit.Pixel);
    public Font LabelFont { get; } = new("Segoe UI Semibold", 11.5f, GraphicsUnit.Pixel);
    public Font HintFont { get; } = new("Segoe UI", 9f);

    /// <summary>Formats a probability for an edge label: up to 3 decimals, tiny values as "&lt;0.001".</summary>
    public static string FormatProbability(double p)
    {
        if (!double.IsFinite(p)) return "?";
        if (p > 0 && p < 0.001) return "<0.001";
        return p.ToString("0.###", CultureInfo.InvariantCulture);
    }

    public void Dispose()
    {
        NodeFont.Dispose();
        NodeSmallFont.Dispose();
        LabelFont.Dispose();
        HintFont.Dispose();
    }
}
