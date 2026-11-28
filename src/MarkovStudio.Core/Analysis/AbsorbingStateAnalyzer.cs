using MarkovStudio.Data;

namespace MarkovStudio.Analysis;

/// <summary>
/// Absorption analysis results.
/// </summary>
/// <param name="TransientStates">Transient states (rows of all matrices below), ascending.</param>
/// <param name="RecurrentClasses">Recurrent classes (columns of <see cref="AbsorptionProbabilities"/>).</param>
/// <param name="FundamentalMatrix">N = (I − Q)⁻¹: N[i, j] = expected visits to transient j starting from transient i.</param>
/// <param name="AbsorptionProbabilities">B = N·R: B[i, c] = probability of ending up in recurrent class c from i.</param>
/// <param name="ExpectedStepsToAbsorption">t = N·1: expected number of steps before entering a recurrent class.</param>
/// <param name="VarianceOfSteps">Var of the absorption time: (2N − I)t − t².</param>
public sealed record AbsorptionResult(
    IReadOnlyList<int> TransientStates,
    IReadOnlyList<CommunicatingClass> RecurrentClasses,
    double[,] FundamentalMatrix,
    double[,] AbsorptionProbabilities,
    double[] ExpectedStepsToAbsorption,
    double[] VarianceOfSteps)
{
    /// <summary>False when every state is recurrent, so there is nothing to be absorbed from.</summary>
    public bool HasTransientStates => TransientStates.Count > 0;
}

/// <summary>
/// Absorption into recurrent classes, generalising the classic absorbing-chain analysis.
/// </summary>
/// <remarks>
/// <para>Order the states as (transient T, recurrent). Then P has the canonical block form
/// <c>[[Q, R], [0, ·]]</c> where Q = P restricted to T × T and R = P from T into the recurrent states.</para>
/// <list type="bullet">
///   <item><description>Starting in a transient state the chain leaves T with probability 1, so Qⁿ → 0 and
///   I − Q is invertible; its inverse N = I + Q + Q² + … is the <b>fundamental matrix</b> (expected visits).</description></item>
///   <item><description><b>Absorption probabilities</b> B = N·R′, where R′ sums R over each recurrent class.
///   For absorbing states each class is a single state, giving the textbook B = N·R.</description></item>
///   <item><description><b>Expected time to absorption</b> t = N·1 and its variance (2N − I)t − t∘t.</description></item>
/// </list>
/// </remarks>
public static class AbsorbingStateAnalyzer
{
    /// <exception cref="InvalidOperationException">I − Q is numerically singular (should not happen for valid chains).</exception>
    public static AbsorptionResult Analyze(TransitionMatrix matrix, StateClassification classification)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(classification);

        var transient = classification.TransientStates;
        var recurrentClasses = classification.RecurrentClasses.ToList();
        int t = transient.Count, r = recurrentClasses.Count;

        if (t == 0)
            return new AbsorptionResult([], recurrentClasses, new double[0, 0], new double[0, r], [], []);

        // I − Q
        var iMinusQ = new double[t, t];
        for (int i = 0; i < t; i++)
            for (int j = 0; j < t; j++)
                iMinusQ[i, j] = (i == j ? 1 : 0) - matrix[transient[i], transient[j]];

        var n = LinearSolver.Invert(iMinusQ)
            ?? throw new InvalidOperationException("I − Q is numerically singular; the absorption analysis cannot be computed.");

        // R′: probability of jumping from each transient state directly into each recurrent class.
        var rPrime = new double[t, r];
        for (int i = 0; i < t; i++)
            for (int c = 0; c < r; c++)
                rPrime[i, c] = NumericSum.CompensatedSequence(recurrentClasses[c].States.Select(s => matrix[transient[i], s]));

        var b = Multiply(n, rPrime);

        var steps = new double[t];
        for (int i = 0; i < t; i++)
            for (int j = 0; j < t; j++)
                steps[i] += n[i, j];

        // Var = (2N − I) t − t²
        var variance = new double[t];
        for (int i = 0; i < t; i++)
        {
            double sum = 0;
            for (int j = 0; j < t; j++)
                sum += (2 * n[i, j] - (i == j ? 1 : 0)) * steps[j];
            variance[i] = Math.Max(0, sum - steps[i] * steps[i]);
        }

        return new AbsorptionResult(transient, recurrentClasses, n, b, steps, variance);
    }

    private static double[,] Multiply(double[,] a, double[,] b)
    {
        int rows = a.GetLength(0), inner = a.GetLength(1), cols = b.GetLength(1);
        var result = new double[rows, cols];
        for (int i = 0; i < rows; i++)
            for (int j = 0; j < cols; j++)
            {
                double sum = 0;
                for (int k = 0; k < inner; k++) sum += a[i, k] * b[k, j];
                result[i, j] = sum;
            }
        return result;
    }
}
