using MarkovStudio.Data;

namespace MarkovStudio.Analysis;

/// <summary>Hitting probabilities and expected hitting times of a target set A.</summary>
/// <param name="Targets">The target states A.</param>
/// <param name="HitProbability">h(i) = P(the chain started at i ever enters A); 1 for i ∈ A.</param>
/// <param name="ExpectedSteps">k(i) = E[steps until A is first entered | X₀ = i]; 0 for i ∈ A, +∞ when h(i) &lt; 1.</param>
/// <param name="ReturnProbability">For a single target a: probability of ever returning to a after leaving it; else null.</param>
/// <param name="MeanReturnTime">For a single target a: expected return time E[T_a⁺ | X₀ = a] (+∞ if return is not certain); else null.</param>
public sealed record HittingTimeResult(
    IReadOnlyList<int> Targets,
    double[] HitProbability,
    double[] ExpectedSteps,
    double? ReturnProbability,
    double? MeanReturnTime);

/// <summary>
/// Solves the hitting equations of a target set A.
/// </summary>
/// <remarks>
/// <para><b>Hitting probabilities</b> are the minimal non-negative solution of
/// h(i) = 1 for i ∈ A, h(i) = Σⱼ P(i, j) h(j) otherwise. States that cannot reach A in the graph have
/// h = 0; on the remaining states U the system (I − P_UU) h_U = P_UA·1 is non-singular because the chain
/// leaves U with probability 1.</para>
/// <para><b>Expected hitting times</b> k(i) = 0 for i ∈ A, k(i) = 1 + Σⱼ P(i, j) k(j) otherwise. They are
/// finite exactly where h(i) = 1; on that set S (which the chain cannot leave except into A) the system
/// (I − P_SS) k_S = 1 is solved directly. Elsewhere k = +∞.</para>
/// <para><b>Returns.</b> For a single state a, the return probability is Σⱼ P(a, j) h(j) and the mean return
/// time is 1 + Σⱼ P(a, j) k(j). For an irreducible chain the latter equals 1 / π(a) (Kac's formula).</para>
/// </remarks>
public static class HittingTimeCalculator
{
    /// <summary>h(i) ≥ 1 − this is treated as "reaches A with certainty".</summary>
    public const double CertaintyTolerance = 1e-9;

    /// <summary>Computes hitting probabilities, expected hitting times and (for one target) return statistics.</summary>
    public static HittingTimeResult Compute(TransitionMatrix matrix, IReadOnlyCollection<int> targets)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(targets);
        int n = matrix.Size;
        if (targets.Count == 0) throw new ArgumentException("Choose at least one target state.", nameof(targets));
        if (targets.Any(t => (uint)t >= (uint)n)) throw new ArgumentOutOfRangeException(nameof(targets));

        var isTarget = new bool[n];
        foreach (int t in targets) isTarget[t] = true;

        var adjacency = StateClassifier.BuildAdjacency(matrix);
        var canReach = StateClassifier.CanReach(adjacency, targets);

        // ---- hitting probabilities ------------------------------------------------------
        var hit = new double[n];
        var u = Enumerable.Range(0, n).Where(i => !isTarget[i] && canReach[i]).ToArray();
        foreach (int t in targets) hit[t] = 1;
        if (u.Length > 0)
        {
            var a = new double[u.Length, u.Length];
            var b = new double[u.Length];
            for (int r = 0; r < u.Length; r++)
            {
                for (int c = 0; c < u.Length; c++)
                    a[r, c] = (r == c ? 1 : 0) - matrix[u[r], u[c]];
                b[r] = NumericSum.CompensatedSequence(targets.Select(t => matrix[u[r], t]));
            }
            var solution = LinearSolver.Solve(a, b)
                ?? throw new InvalidOperationException("The hitting-probability system is numerically singular.");
            for (int r = 0; r < u.Length; r++) hit[u[r]] = Math.Clamp(solution[r], 0, 1);
        }

        // ---- expected hitting times -----------------------------------------------------
        var steps = new double[n];
        var certain = Enumerable.Range(0, n).Where(i => !isTarget[i] && hit[i] >= 1 - CertaintyTolerance).ToArray();
        for (int i = 0; i < n; i++)
            if (!isTarget[i] && hit[i] < 1 - CertaintyTolerance) steps[i] = double.PositiveInfinity;

        if (certain.Length > 0)
        {
            var a = new double[certain.Length, certain.Length];
            var b = Enumerable.Repeat(1.0, certain.Length).ToArray();
            for (int r = 0; r < certain.Length; r++)
                for (int c = 0; c < certain.Length; c++)
                    a[r, c] = (r == c ? 1 : 0) - matrix[certain[r], certain[c]];
            var solution = LinearSolver.Solve(a, b)
                ?? throw new InvalidOperationException("The expected-hitting-time system is numerically singular.");
            for (int r = 0; r < certain.Length; r++) steps[certain[r]] = solution[r];
        }

        // ---- return statistics for a single target ----------------------------------------
        double? returnProbability = null, meanReturn = null;
        if (targets.Count == 1)
        {
            int a = targets.First();
            double probability = 0, time = 1;
            for (int j = 0; j < n; j++)
            {
                double p = matrix[a, j];
                if (p <= 0) continue;
                probability += p * hit[j];
                time += p * steps[j]; // steps[a] = 0, so staying put contributes exactly one step
            }
            returnProbability = Math.Min(1, probability);
            meanReturn = probability >= 1 - CertaintyTolerance ? time : double.PositiveInfinity;
        }

        return new HittingTimeResult([.. targets.Order()], hit, steps, returnProbability, meanReturn);
    }
}
