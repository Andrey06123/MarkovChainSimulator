using System.Globalization;
using MarkovStudio.Models;
using MarkovStudio.Services;
using MarkovStudio.Validation;

namespace MarkovStudio.Estimation;

/// <summary>What to do with a state that was never observed leaving (its row has no counts).</summary>
public enum EmptyRowHandling
{
    /// <summary>P(i → i) = 1: the state is treated as absorbing (e.g. "Exit" at the end of every sequence).</summary>
    MakeAbsorbing,

    /// <summary>All next states equally likely: "we know nothing, so assume nothing".</summary>
    Uniform,

    /// <summary>Leave the row at 0 so that the editor reports it and the user decides.</summary>
    LeaveEmpty,
}

/// <summary>How to set the initial distribution π(0) of the estimated chain.</summary>
public enum InitialDistributionSource
{
    /// <summary>From the data: first states of the sequences, or the share of observations per state for a count table.</summary>
    FromData,

    /// <summary>Uniform over all states.</summary>
    Uniform,
}

/// <summary>Options for <see cref="TransitionMatrixEstimator"/>.</summary>
/// <param name="EmptyRows">Handling of states without any observed outgoing transition.</param>
/// <param name="Smoothing">
/// Additive (Laplace) pseudo-count α ≥ 0 added to every cell: p̂ = (c + α) / (n + kα). α = 0 gives the
/// maximum-likelihood estimate; α &gt; 0 avoids probabilities of exactly 0 for unseen transitions.
/// </param>
/// <param name="Initial">Source of π(0).</param>
public sealed record EstimationOptions(
    EmptyRowHandling EmptyRows = EmptyRowHandling.MakeAbsorbing,
    double Smoothing = 0,
    InitialDistributionSource Initial = InitialDistributionSource.FromData);

/// <summary>An estimated chain together with the data it was estimated from.</summary>
/// <param name="Chain">The estimated chain.</param>
/// <param name="Counts">Observed transition counts c(i, j) (before smoothing).</param>
/// <param name="RowTotals">n(i) = Σⱼ c(i, j): number of observed transitions out of each state.</param>
/// <param name="EmptyRows">States with n(i) = 0.</param>
/// <param name="Validation">Validation of <paramref name="Chain"/>.</param>
/// <param name="Notes">Explanations of everything that was decided on the user's behalf.</param>
public sealed record EstimationResult(
    MarkovChain Chain,
    double[,] Counts,
    double[] RowTotals,
    IReadOnlyList<int> EmptyRows,
    ValidationResult Validation,
    IReadOnlyList<string> Notes)
{
    /// <summary>Total number of observed transitions.</summary>
    public double TotalTransitions => RowTotals.Sum();
}

/// <summary>
/// Builds a transition matrix from observed data.
/// </summary>
/// <remarks>
/// <para><b>Maximum-likelihood estimate.</b> Given counts c(i, j) of observed transitions i → j, the
/// likelihood ∏ p(i, j)^c(i, j) subject to Σⱼ p(i, j) = 1 is maximised by
/// p̂(i, j) = c(i, j) / n(i) with n(i) = Σⱼ c(i, j): each row is the observed relative frequency.</para>
/// <para><b>Uncertainty.</b> Each estimate rests on n(i) observations; its standard error is about
/// √(p̂(1 − p̂) / n(i)), so rows with few observations are unreliable (<see cref="StandardError"/>).</para>
/// <para><b>Smoothing.</b> With α &gt; 0 the estimate becomes (c + α) / (n + kα) (add-α / Laplace smoothing),
/// which never assigns probability 0 to an unseen transition.</para>
/// </remarks>
public static class TransitionMatrixEstimator
{
    /// <summary>Estimates a chain from a table of transition counts.</summary>
    /// <param name="stateNames">Names of the k states (rows and columns of <paramref name="counts"/>).</param>
    /// <param name="counts">k × k non-negative counts (may be fractional, e.g. weights).</param>
    /// <param name="options">Estimation options.</param>
    /// <param name="initialWeights">Weights for π(0) when <see cref="InitialDistributionSource.FromData"/>; defaults to the row totals.</param>
    /// <exception cref="MarkovChainFileException">The counts are not a valid count table.</exception>
    public static EstimationResult FromCounts(IReadOnlyList<string> stateNames, double[,] counts,
        EstimationOptions? options = null, IReadOnlyList<double>? initialWeights = null)
    {
        ArgumentNullException.ThrowIfNull(stateNames);
        ArgumentNullException.ThrowIfNull(counts);
        options ??= new EstimationOptions();
        int k = stateNames.Count;

        if (k == 0) throw new MarkovChainFileException("The data contains no states.");
        if (counts.GetLength(0) != k || counts.GetLength(1) != k)
            throw new MarkovChainFileException($"The count table must be {k} × {k}.");
        if (!(options.Smoothing >= 0) || double.IsInfinity(options.Smoothing))
            throw new MarkovChainFileException("The smoothing value α must be a non-negative number.");

        for (int i = 0; i < k; i++)
            for (int j = 0; j < k; j++)
                if (!double.IsFinite(counts[i, j]) || counts[i, j] < 0)
                    throw new MarkovChainFileException(
                        $"The count for {stateNames[i]} → {stateNames[j]} is {counts[i, j].ToString(CultureInfo.InvariantCulture)}; counts must be non-negative numbers.");

        var notes = new List<string>();
        var rowTotals = new double[k];
        for (int i = 0; i < k; i++)
            for (int j = 0; j < k; j++)
                rowTotals[i] += counts[i, j];

        double alpha = options.Smoothing;
        var emptyRows = Enumerable.Range(0, k).Where(i => rowTotals[i] == 0).ToList();
        var probabilities = new double[k, k];

        for (int i = 0; i < k; i++)
        {
            if (rowTotals[i] == 0 && alpha == 0)
            {
                switch (options.EmptyRows)
                {
                    case EmptyRowHandling.MakeAbsorbing:
                        probabilities[i, i] = 1;
                        break;
                    case EmptyRowHandling.Uniform:
                        for (int j = 0; j < k; j++) probabilities[i, j] = 1.0 / k;
                        break;
                    case EmptyRowHandling.LeaveEmpty:
                        break; // reported by the validator
                }
                continue;
            }

            double denominator = rowTotals[i] + k * alpha;
            for (int j = 0; j < k; j++)
                probabilities[i, j] = (counts[i, j] + alpha) / denominator;
        }

        if (emptyRows.Count > 0)
        {
            string list = string.Join(", ", emptyRows.Select(i => stateNames[i]));
            notes.Add(alpha > 0
                ? $"No transitions out of {list} were observed; with smoothing their rows are uniform."
                : options.EmptyRows switch
                {
                    EmptyRowHandling.MakeAbsorbing => $"No transitions out of {list} were observed, so they were made absorbing (P = 1 to itself).",
                    EmptyRowHandling.Uniform => $"No transitions out of {list} were observed, so their rows were made uniform.",
                    _ => $"No transitions out of {list} were observed; their rows were left empty and must be filled in.",
                });
        }
        if (alpha > 0)
            notes.Add($"Add-α smoothing with α = {alpha.ToString(CultureInfo.InvariantCulture)} was applied to every cell.");

        // Initial distribution
        double[] initial;
        var weights = initialWeights?.ToArray() ?? rowTotals;
        if (options.Initial == InitialDistributionSource.Uniform || weights.Sum() <= 0)
        {
            initial = Enumerable.Repeat(1.0 / k, k).ToArray();
            if (options.Initial == InitialDistributionSource.FromData)
                notes.Add("The data gives no information about the starting state; π(0) was set to uniform.");
        }
        else
        {
            double total = weights.Sum();
            initial = weights.Select(w => w / total).ToArray();
        }

        var chain = MarkovChain.Create("Estimated chain", stateNames, probabilities, initial,
            $"Estimated from {rowTotals.Sum().ToString("N0", CultureInfo.InvariantCulture)} observed transitions.");
        return new EstimationResult(chain, (double[,])counts.Clone(), rowTotals, emptyRows,
            MarkovChainValidator.Default.Validate(chain), notes);
    }

    /// <summary>
    /// Estimates a chain from observed sequences of states. States are ordered by first appearance;
    /// every consecutive pair (Xₜ, Xₜ₊₁) inside a sequence counts as one transition. π(0) (from data)
    /// is the frequency of each state as the first element of a sequence.
    /// </summary>
    /// <exception cref="MarkovChainFileException">There are no states in the data.</exception>
    public static EstimationResult FromSequences(IReadOnlyList<IReadOnlyList<string>> sequences, EstimationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sequences);
        var names = new List<string>();
        var index = new Dictionary<string, int>(MarkovChain.StateNameComparer);

        int IndexOf(string state)
        {
            string name = state.Trim();
            if (!index.TryGetValue(name, out int i))
            {
                i = names.Count;
                names.Add(name);
                index[name] = i;
            }
            return i;
        }

        foreach (var sequence in sequences)
            foreach (string state in sequence)
                IndexOf(state);

        if (names.Count == 0)
            throw new MarkovChainFileException("The data contains no states. Enter one sequence per line, e.g. “Sunny → Cloudy → Rainy”.");

        int k = names.Count;
        var counts = new double[k, k];
        var firstStates = new double[k];
        foreach (var sequence in sequences.Where(s => s.Count > 0))
        {
            firstStates[index[sequence[0].Trim()]]++;
            for (int t = 0; t + 1 < sequence.Count; t++)
                counts[index[sequence[t].Trim()], index[sequence[t + 1].Trim()]]++;
        }

        var result = FromCounts(names, counts, options, firstStates);
        int usable = sequences.Count(s => s.Count > 0);
        var notes = new List<string> { $"{usable} sequence{(usable == 1 ? "" : "s")} with {result.TotalTransitions:N0} transitions between {k} states." };
        if (usable == 1 && (options?.Initial ?? InitialDistributionSource.FromData) == InitialDistributionSource.FromData)
            notes.Add($"With a single sequence, π(0) starts in its first state ({names[index[sequences.First(s => s.Count > 0)[0].Trim()]]}).");
        return result with { Notes = notes.Concat(result.Notes).ToList() };
    }

    /// <summary>Approximate standard error √(p̂(1 − p̂) / n) of an estimated probability based on n observations.</summary>
    public static double StandardError(double probability, double observations)
        => observations > 0 ? Math.Sqrt(Math.Clamp(probability, 0, 1) * (1 - Math.Clamp(probability, 0, 1)) / observations) : double.NaN;
}
