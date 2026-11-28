namespace MarkovStudio.Estimation;

/// <summary>
/// Parses observed state sequences from text: one sequence per line.
/// </summary>
/// <remarks>
/// <para>The separator is detected per line, so state names may contain spaces where the
/// separator is not a space:</para>
/// <list type="number">
///   <item><description>Arrows: <c>Sunny → Cloudy -&gt; Rainy</c></description></item>
///   <item><description>Otherwise tab, semicolon or comma: <c>Product page, Cart, Checkout</c></description></item>
///   <item><description>Otherwise whitespace: <c>A B B A C</c></description></item>
/// </list>
/// <para>Blank lines and lines starting with <c>#</c> are ignored; empty tokens are skipped.</para>
/// </remarks>
public static class SequenceParser
{
    /// <summary>Parses <paramref name="text"/> into sequences of state names.</summary>
    public static IReadOnlyList<IReadOnlyList<string>> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var sequences = new List<IReadOnlyList<string>>();

        foreach (string rawLine in text.Replace("\r\n", "\n").Split('\n'))
        {
            string line = rawLine.Trim().TrimStart('﻿');
            if (line.Length == 0 || line.StartsWith('#')) continue;

            string[] tokens;
            if (line.Contains('→') || line.Contains("->"))
                tokens = line.Replace("->", "→").Split('→');
            else if (line.Contains('\t'))
                tokens = line.Split('\t');
            else if (line.Contains(';'))
                tokens = line.Split(';');
            else if (line.Contains(','))
                tokens = line.Split(',');
            else
                tokens = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

            var states = tokens.Select(t => t.Trim()).Where(t => t.Length > 0).ToList();
            if (states.Count > 0) sequences.Add(states);
        }
        return sequences;
    }
}
