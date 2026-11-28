using System.Globalization;

namespace MarkovStudio.Data;

/// <summary>
/// Converts between user-entered text and probability values.
/// </summary>
/// <remarks>
/// <para>Accepted input formats (surrounding whitespace is ignored):</para>
/// <list type="bullet">
///   <item><description>Decimals with either separator: <c>0.25</c>, <c>0,25</c>, <c>.5</c>, <c>1e-3</c></description></item>
///   <item><description>Fractions: <c>1/3</c>, <c>2 / 7</c> — exact rational input is natural for Markov chains</description></item>
///   <item><description>Percentages: <c>25%</c>, <c>12.5 %</c></description></item>
///   <item><description>Empty text, meaning 0 (no transition)</description></item>
/// </list>
/// <para>
/// Parsing only checks that the text is a finite number. Whether it is a <i>valid probability</i>
/// (inside [0, 1], row sums equal 1) is decided by the validator, so out-of-range values such
/// as <c>1.5</c> parse successfully and are then reported, never silently clamped.
/// </para>
/// </remarks>
public static class ProbabilityText
{
    /// <summary>
    /// Tries to parse <paramref name="text"/> as a number.
    /// </summary>
    /// <param name="text">The text typed by the user.</param>
    /// <param name="value">The parsed value, or 0 on failure.</param>
    /// <param name="error">A user-facing explanation when parsing fails; otherwise null.</param>
    /// <returns>True when the text represents a finite number.</returns>
    public static bool TryParse(string? text, out double value, out string? error)
    {
        value = 0;
        error = null;
        string trimmed = (text ?? string.Empty).Trim();

        if (trimmed.Length == 0)
            return true; // An empty cell means "no transition".

        if (trimmed.EndsWith('%'))
        {
            if (!TryParseDecimal(trimmed[..^1], out double percent))
                return Fail($"“{trimmed}” is not a valid percentage.", out error);
            value = percent / 100.0;
            return true;
        }

        int slash = trimmed.IndexOf('/');
        if (slash >= 0)
        {
            if (!TryParseDecimal(trimmed[..slash], out double numerator) ||
                !TryParseDecimal(trimmed[(slash + 1)..], out double denominator))
                return Fail($"“{trimmed}” is not a valid fraction. Use a form like 1/3.", out error);
            if (denominator == 0)
                return Fail($"“{trimmed}” divides by zero.", out error);
            value = numerator / denominator;
            return true;
        }

        if (!TryParseDecimal(trimmed, out value))
            return Fail($"“{trimmed}” is not a number. Enter a decimal (0.25), fraction (1/4) or percentage (25%).", out error);
        return true;
    }

    /// <summary>Parses <paramref name="text"/> or throws <see cref="FormatException"/> with a readable message.</summary>
    public static double Parse(string? text)
        => TryParse(text, out double value, out string? error) ? value : throw new FormatException(error);

    /// <summary>Formats a probability for display in an editable cell (up to 10 significant decimals, invariant culture).</summary>
    public static string Format(double value)
    {
        if (double.IsNaN(value)) return "NaN";
        if (double.IsInfinity(value)) return value > 0 ? "∞" : "−∞";
        return value.ToString("0.##########", CultureInfo.InvariantCulture);
    }

    /// <summary>Formats a number inside a message; tiny non-zero values use scientific notation.</summary>
    public static string FormatForMessage(double value)
    {
        if (!double.IsFinite(value)) return Format(value);
        double magnitude = Math.Abs(value);
        return magnitude != 0 && magnitude < 1e-4
            ? value.ToString("0.##E+0", CultureInfo.InvariantCulture)
            : value.ToString("0.######", CultureInfo.InvariantCulture);
    }

    private static bool TryParseDecimal(string text, out double value)
    {
        // Probabilities never need thousands separators, so ',' can safely be treated as a
        // decimal separator. This lets users type in either the invariant or a European style.
        string normalised = text.Trim().Replace(',', '.');
        bool ok = double.TryParse(
            normalised,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture,
            out value);

        // Rejects "NaN"/"Infinity" (not matched by the styles above) and overflow such as 1e400.
        return ok && double.IsFinite(value);
    }

    private static bool Fail(string message, out string? error)
    {
        error = message;
        return false;
    }
}
