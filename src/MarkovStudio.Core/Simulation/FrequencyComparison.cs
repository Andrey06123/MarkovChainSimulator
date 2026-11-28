using MarkovStudio.Models;

namespace MarkovStudio.Simulation;

/// <summary>One state's observed vs. theoretical frequency.</summary>
/// <param name="StateIndex">The state.</param>
/// <param name="ObservedCount">How many samples fell into the state.</param>
/// <param name="ObservedFrequency">ObservedCount / total.</param>
/// <param name="ExpectedProbability">Theoretical probability p.</param>
/// <param name="Difference">Observed − expected.</param>
/// <param name="AcceptanceLow">Lower end of the 95 % range p ± 1.96·√(p(1−p)/N), or null when samples are dependent.</param>
/// <param name="AcceptanceHigh">Upper end of that range, or null.</param>
/// <param name="WithinRange">Whether the observed frequency lies in the range, or null when not applicable.</param>
public sealed record FrequencyRow(
    int StateIndex,
    long ObservedCount,
    double ObservedFrequency,
    double ExpectedProbability,
    double Difference,
    double? AcceptanceLow,
    double? AcceptanceHigh,
    bool? WithinRange);

/// <summary>Result of Pearson's χ² goodness-of-fit test.</summary>
/// <param name="Statistic">χ² = Σ (O − E)² / E over states with E &gt; 0 (∞ if a state with E = 0 was observed).</param>
/// <param name="DegreesOfFreedom">(number of states with E &gt; 0) − 1.</param>
/// <param name="PValue">P(χ²_df ≥ statistic).</param>
/// <param name="IsReliable">False when some expected count is below 5 (the χ² approximation is then poor).</param>
public sealed record ChiSquareTest(double Statistic, int DegreesOfFreedom, double PValue, bool IsReliable);

/// <summary>
/// Compares observed state counts with theoretical probabilities.
/// </summary>
/// <remarks>
/// For <b>independent</b> samples (e.g. the final state of independent runs) each count is
/// Binomial(N, p), so the observed frequency should fall inside p ± 1.96·√(p(1−p)/N) about 95 % of
/// the time, and Pearson's χ² test checks all states jointly. For <b>dependent</b> samples (all states
/// along a path) those formulas underestimate the variance, so only distances are reported.
/// </remarks>
public sealed class FrequencyComparison
{
    private FrequencyComparison(IReadOnlyList<FrequencyRow> rows, long total, double totalVariation, ChiSquareTest? chiSquare)
    {
        Rows = rows;
        Total = total;
        TotalVariationDistance = totalVariation;
        ChiSquare = chiSquare;
    }

    /// <summary>One row per state.</summary>
    public IReadOnlyList<FrequencyRow> Rows { get; }

    /// <summary>Total number of samples N.</summary>
    public long Total { get; }

    /// <summary>½ Σ |observed − expected|.</summary>
    public double TotalVariationDistance { get; }

    /// <summary>The χ² test, or null for dependent samples (or fewer than two possible states).</summary>
    public ChiSquareTest? ChiSquare { get; }

    /// <summary>Builds the comparison.</summary>
    public static FrequencyComparison Create(IReadOnlyList<long> counts, ProbabilityDistribution expected, bool samplesAreIndependent)
    {
        ArgumentNullException.ThrowIfNull(counts);
        ArgumentNullException.ThrowIfNull(expected);
        if (counts.Count != expected.Count)
            throw new ArgumentException("Counts and expected probabilities must cover the same states.", nameof(expected));

        long total = counts.Sum();
        if (total <= 0) throw new ArgumentException("There are no samples to compare.", nameof(counts));

        var rows = new List<FrequencyRow>(counts.Count);
        double tv = 0;
        for (int i = 0; i < counts.Count; i++)
        {
            double observed = counts[i] / (double)total;
            double p = Math.Clamp(expected[i], 0, 1);
            tv += Math.Abs(observed - p);

            double? low = null, high = null;
            bool? within = null;
            if (samplesAreIndependent)
            {
                double halfWidth = Statistics.Z95 * Math.Sqrt(p * (1 - p) / total);
                low = Math.Max(0, p - halfWidth);
                high = Math.Min(1, p + halfWidth);
                // With p = 0 or 1 the range collapses to a point; allow for rounding of p itself.
                within = observed >= low - 1e-12 && observed <= high + 1e-12;
            }
            rows.Add(new FrequencyRow(i, counts[i], observed, p, observed - p, low, high, within));
        }

        return new FrequencyComparison(rows, total, tv / 2, samplesAreIndependent ? ChiSquareTestFor(counts, expected, total) : null);
    }

    private static ChiSquareTest? ChiSquareTestFor(IReadOnlyList<long> counts, ProbabilityDistribution expected, long total)
    {
        int categories = 0;
        double statistic = 0;
        bool reliable = true;

        for (int i = 0; i < counts.Count; i++)
        {
            double expectedCount = total * Math.Clamp(expected[i], 0, 1);
            if (expectedCount <= 0)
            {
                // A state that is theoretically impossible but was observed contradicts the model outright.
                if (counts[i] > 0) statistic = double.PositiveInfinity;
                continue;
            }
            categories++;
            if (expectedCount < 5) reliable = false;
            double difference = counts[i] - expectedCount;
            statistic += difference * difference / expectedCount;
        }

        if (categories < 2) return null; // only one possible state: nothing to test
        int df = categories - 1;
        return new ChiSquareTest(statistic, df, Statistics.ChiSquareUpperTail(statistic, df), reliable);
    }
}
