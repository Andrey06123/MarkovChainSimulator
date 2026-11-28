using MarkovStudio.Models;

namespace MarkovStudio.Data;

/// <summary>
/// Linear-algebra operations on square matrices and row vectors, following the row-vector
/// convention π(t+1) = π(t) × P used throughout Markov Studio.
/// </summary>
/// <remarks>
/// <para>
/// All methods are pure: inputs are never modified and new objects are returned.
/// </para>
/// <para>
/// Inner products are accumulated with compensated summation so that, for a valid stochastic
/// matrix, row sums of products and powers stay within a few ulps of 1 even after many steps.
/// </para>
/// </remarks>
public static class MatrixOperations
{
    /// <summary>Returns the matrix product A × B.</summary>
    /// <remarks>
    /// If A and B are stochastic, so is A × B: (A×B)[i,j] is the probability of going from i to j
    /// in "one A-step followed by one B-step". Complexity O(n³).
    /// </remarks>
    public static TransitionMatrix Multiply(TransitionMatrix a, TransitionMatrix b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        RequireSameSize(a.Size, b.Size, nameof(b));

        int n = a.Size;
        double[,] left = a.RawValues, right = b.RawValues;
        var result = new double[n, n];
        var terms = new double[n];

        for (int i = 0; i < n; i++)
        {
            for (int j = 0; j < n; j++)
            {
                for (int k = 0; k < n; k++)
                    terms[k] = left[i, k] * right[k, j];
                result[i, j] = NumericSum.Compensated(terms);
            }
        }
        return TransitionMatrix.Wrap(result);
    }

    /// <summary>Returns the row vector π × P, i.e. the distribution one step after π.</summary>
    /// <remarks>(π × P)[j] = Σᵢ πᵢ · P[i, j]. Complexity O(n²).</remarks>
    public static ProbabilityDistribution Multiply(ProbabilityDistribution distribution, TransitionMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        ArgumentNullException.ThrowIfNull(matrix);
        RequireSameSize(matrix.Size, distribution.Count, nameof(distribution));

        int n = matrix.Size;
        double[,] p = matrix.RawValues;
        var result = new double[n];
        var terms = new double[n];

        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
                terms[i] = distribution[i] * p[i, j];
            result[j] = NumericSum.Compensated(terms);
        }
        return new ProbabilityDistribution(result);
    }

    /// <summary>Returns Pⁿ, the n-step transition matrix (P⁰ = I).</summary>
    /// <remarks>
    /// Pⁿ[i, j] = P(X(t+n) = j | X(t) = i) (Chapman–Kolmogorov). Computed by binary
    /// exponentiation ("repeated squaring"): O(n³ · log₂ power) instead of O(n³ · power).
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="power"/> is negative.</exception>
    public static TransitionMatrix Power(TransitionMatrix matrix, int power)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentOutOfRangeException.ThrowIfNegative(power);

        TransitionMatrix result = TransitionMatrix.Identity(matrix.Size);
        TransitionMatrix square = matrix.Clone();

        // Invariant: result × squareʳᵉᵐᵃⁱⁿⁱⁿᵍ = matrix^power.
        while (power > 0)
        {
            if ((power & 1) == 1)
                result = Multiply(result, square);
            power >>= 1;
            if (power > 0)
                square = Multiply(square, square);
        }
        return result;
    }

    /// <summary>Returns π(n) = π(0) × Pⁿ.</summary>
    /// <remarks>
    /// Uses <paramref name="steps"/> vector–matrix products (O(steps · n²)), which for typical step
    /// counts is both faster and slightly more accurate than forming Pⁿ explicitly.
    /// </remarks>
    public static ProbabilityDistribution DistributionAfter(ProbabilityDistribution initial, TransitionMatrix matrix, int steps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        var current = initial;
        for (int step = 0; step < steps; step++)
            current = Multiply(current, matrix);
        return current;
    }

    /// <summary>Returns the sequence π(0), π(1), …, π(steps) (steps + 1 distributions).</summary>
    public static IReadOnlyList<ProbabilityDistribution> Evolve(ProbabilityDistribution initial, TransitionMatrix matrix, int steps)
    {
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentOutOfRangeException.ThrowIfNegative(steps);

        var history = new List<ProbabilityDistribution>(steps + 1) { initial };
        for (int step = 0; step < steps; step++)
            history.Add(Multiply(history[^1], matrix));
        return history;
    }

    /// <summary>Returns the transpose Pᵀ.</summary>
    public static TransitionMatrix Transpose(TransitionMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        int n = matrix.Size;
        double[,] source = matrix.RawValues;
        var result = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                result[j, i] = source[i, j];
        return TransitionMatrix.Wrap(result);
    }

    /// <summary>Returns max |A[i,j] − B[i,j]| (the max-norm of A − B), used for convergence checks.</summary>
    public static double MaxAbsoluteDifference(TransitionMatrix a, TransitionMatrix b)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        RequireSameSize(a.Size, b.Size, nameof(b));

        double max = 0;
        double[,] left = a.RawValues, right = b.RawValues;
        for (int i = 0; i < a.Size; i++)
            for (int j = 0; j < a.Size; j++)
                max = Math.Max(max, Math.Abs(left[i, j] - right[i, j]));
        return max;
    }

    private static void RequireSameSize(int expected, int actual, string paramName)
    {
        if (expected != actual)
            throw new ArgumentException($"Dimension mismatch: expected size {expected} but got {actual}.", paramName);
    }
}
