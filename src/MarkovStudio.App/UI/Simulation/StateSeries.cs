using MarkovStudio.Visualization.Charts;

namespace MarkovStudio.UI.Simulation;

/// <summary>A chart series that represents one state, or several states folded together ("Other").</summary>
/// <param name="StateIndices">States whose values are summed into this series.</param>
/// <param name="Name">Legend name.</param>
/// <param name="Color">Series colour.</param>
internal sealed record StateSeries(int[] StateIndices, string Name, Color Color)
{
    /// <summary>Sum of this series' states in a probability vector.</summary>
    public double ValueOf(IReadOnlyList<double> distribution)
        => StateIndices.Sum(i => distribution[i]);

    /// <summary>
    /// Assigns chart series to states. With at most <see cref="ChartPalette.MaxSeries"/> states each
    /// state gets its own colour in state order. With more, the most important states (by
    /// <paramref name="importance"/>) keep a colour and the rest are folded into a grey "Other" series,
    /// because colours must never be cycled (two states sharing a colour would be indistinguishable).
    /// </summary>
    public static IReadOnlyList<StateSeries> Assign(IReadOnlyList<string> stateNames, Func<int, double> importance)
    {
        int n = stateNames.Count;
        if (n <= ChartPalette.MaxSeries)
            return Enumerable.Range(0, n).Select(i => new StateSeries([i], stateNames[i], ChartPalette.Slot(i))).ToList();

        int keep = ChartPalette.MaxSeries - 1;
        var kept = Enumerable.Range(0, n)
            .OrderByDescending(importance)
            .ThenBy(i => i)
            .Take(keep)
            .OrderBy(i => i) // colours follow state order, not rank
            .ToArray();
        var folded = Enumerable.Range(0, n).Except(kept).ToArray();

        var series = kept.Select((state, slot) => new StateSeries([state], stateNames[state], ChartPalette.Slot(slot))).ToList();
        series.Add(new StateSeries(folded, $"Other ({folded.Length} states)", ChartPalette.Other));
        return series;
    }
}
