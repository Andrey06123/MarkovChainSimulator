using MarkovStudio.Data;

namespace MarkovStudio.Models;

/// <summary>
/// Explicit, user-invoked editing helpers for <see cref="MarkovChain"/>.
/// </summary>
/// <remarks>
/// These operations change probabilities, so they are only ever run when the user asks for them
/// (e.g. a "Normalise row" button). Nothing here runs automatically; that keeps the rule that
/// invalid input is never silently corrected. Each operation applies all its changes as one
/// batched update.
/// </remarks>
public static class MarkovChainEditing
{
    /// <summary>
    /// Divides every entry of row <paramref name="row"/> by the row sum so that it sums to 1,
    /// keeping the relative proportions (e.g. 2, 1, 1 → 0.5, 0.25, 0.25).
    /// </summary>
    /// <returns>False with an explanation if the row contains negative/non-finite values or sums to 0.</returns>
    public static bool TryNormalizeRow(this MarkovChain chain, int row, out string? error)
    {
        ArgumentNullException.ThrowIfNull(chain);
        double[] values = chain.GetTransitionRow(row);
        string name = chain.States[row].Name;

        if (values.Any(v => !double.IsFinite(v) || v < 0))
            return Fail($"Row “{name}” contains negative or non-numeric values, so it cannot be normalised.", out error);

        double sum = NumericSum.Compensated(values);
        if (sum <= 0)
            return Fail($"Row “{name}” sums to 0; there are no proportions to normalise.", out error);

        chain.BeginUpdate();
        try
        {
            for (int j = 0; j < values.Length; j++)
                chain.SetTransitionProbability(row, j, values[j] / sum);
        }
        finally
        {
            chain.EndUpdate();
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Sets the self-loop P[row, row] to whatever probability is left over so that the row sums
    /// to 1: P[row, row] = 1 − Σⱼ≠row P[row, j].
    /// </summary>
    /// <param name="chain">The chain to edit.</param>
    /// <param name="row">Index of the state whose row is completed.</param>
    /// <param name="error">Explanation when the operation is impossible.</param>
    /// <param name="tolerance">A remainder in [−tolerance, 0) is treated as 0 (rounding noise).</param>
    /// <returns>False if the other entries are invalid or already exceed 1.</returns>
    public static bool TryCompleteRowWithSelfLoop(this MarkovChain chain, int row, out string? error, double tolerance = 1e-9)
    {
        ArgumentNullException.ThrowIfNull(chain);
        double[] values = chain.GetTransitionRow(row);
        string name = chain.States[row].Name;

        var others = values.Where((_, j) => j != row).ToArray();
        if (others.Any(v => !double.IsFinite(v)))
            return Fail($"Row “{name}” contains non-numeric values.", out error);

        double remainder = 1.0 - NumericSum.Compensated(others);
        if (remainder < -tolerance)
            return Fail($"The other entries of row “{name}” already sum to {ProbabilityText.FormatForMessage(1 - remainder)}, which is more than 1.", out error);

        chain.SetTransitionProbability(row, row, Math.Max(0.0, remainder));
        error = null;
        return true;
    }

    /// <summary>Sets π(0) to the uniform distribution (1/n for every state).</summary>
    public static void SetUniformInitialDistribution(this MarkovChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        if (chain.StateCount > 0)
            chain.SetInitialDistribution(ProbabilityDistribution.Uniform(chain.StateCount));
    }

    /// <summary>Makes the chain start in state <paramref name="index"/> with certainty.</summary>
    public static void SetInitialState(this MarkovChain chain, int index)
    {
        ArgumentNullException.ThrowIfNull(chain);
        chain.SetInitialDistribution(ProbabilityDistribution.PointMass(chain.StateCount, index));
    }

    /// <summary>
    /// Indices of the other states that have a positive probability of moving into state
    /// <paramref name="index"/>. Removing that state breaks those rows.
    /// </summary>
    public static IReadOnlyList<int> GetPredecessors(this MarkovChain chain, int index)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var predecessors = new List<int>();
        for (int i = 0; i < chain.StateCount; i++)
        {
            double p = chain.GetTransitionProbability(i, index);
            if (i != index && (p > 0 || !double.IsFinite(p)))
                predecessors.Add(i);
        }
        return predecessors;
    }

    private static bool Fail(string message, out string? error)
    {
        error = message;
        return false;
    }
}
