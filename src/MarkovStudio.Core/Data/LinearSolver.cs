namespace MarkovStudio.Data;

/// <summary>
/// Dense linear-system solver: Gaussian elimination with partial pivoting.
/// </summary>
/// <remarks>
/// Partial pivoting (choosing the largest available pivot in each column) keeps the elimination
/// numerically stable for the well-conditioned systems that arise in Markov chain analysis
/// (I − Q, P − I with a normalisation row). A pivot smaller than
/// <c>tolerance × max|A|</c> means the matrix is numerically singular and the solver returns null
/// instead of producing meaningless numbers.
/// </remarks>
public static class LinearSolver
{
    /// <summary>Default relative singularity tolerance.</summary>
    public const double DefaultTolerance = 1e-12;

    /// <summary>Solves A·x = b. Returns null when A is (numerically) singular.</summary>
    public static double[]? Solve(double[,] a, double[] b, double tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(b);
        var rhs = new double[b.Length, 1];
        for (int i = 0; i < b.Length; i++) rhs[i, 0] = b[i];

        var x = Solve(a, rhs, tolerance);
        if (x is null) return null;
        var result = new double[b.Length];
        for (int i = 0; i < b.Length; i++) result[i] = x[i, 0];
        return result;
    }

    /// <summary>Solves A·X = B for a matrix of right-hand sides. Returns null when A is singular.</summary>
    public static double[,]? Solve(double[,] a, double[,] b, double tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        int n = a.GetLength(0);
        if (a.GetLength(1) != n) throw new ArgumentException("A must be square.", nameof(a));
        if (b.GetLength(0) != n) throw new ArgumentException("B must have as many rows as A.", nameof(b));
        int m = b.GetLength(1);
        if (n == 0) return new double[0, m];

        var lu = (double[,])a.Clone();
        var x = (double[,])b.Clone();

        double scale = 0;
        foreach (double v in lu) scale = Math.Max(scale, Math.Abs(v));
        if (scale == 0) return null;
        double threshold = tolerance * scale;

        // Forward elimination with partial pivoting.
        for (int col = 0; col < n; col++)
        {
            int pivot = col;
            for (int row = col + 1; row < n; row++)
                if (Math.Abs(lu[row, col]) > Math.Abs(lu[pivot, col])) pivot = row;

            if (Math.Abs(lu[pivot, col]) <= threshold) return null;

            if (pivot != col)
            {
                SwapRows(lu, pivot, col);
                SwapRows(x, pivot, col);
            }

            for (int row = col + 1; row < n; row++)
            {
                double factor = lu[row, col] / lu[col, col];
                if (factor == 0) continue;
                lu[row, col] = 0;
                for (int k = col + 1; k < n; k++) lu[row, k] -= factor * lu[col, k];
                for (int k = 0; k < m; k++) x[row, k] -= factor * x[col, k];
            }
        }

        // Back substitution.
        for (int row = n - 1; row >= 0; row--)
        {
            for (int k = 0; k < m; k++)
            {
                double sum = x[row, k];
                for (int c = row + 1; c < n; c++) sum -= lu[row, c] * x[c, k];
                x[row, k] = sum / lu[row, row];
            }
        }
        return x;
    }

    /// <summary>Returns A⁻¹, or null when A is singular.</summary>
    public static double[,]? Invert(double[,] a, double tolerance = DefaultTolerance)
    {
        ArgumentNullException.ThrowIfNull(a);
        int n = a.GetLength(0);
        var identity = new double[n, n];
        for (int i = 0; i < n; i++) identity[i, i] = 1;
        return Solve(a, identity, tolerance);
    }

    private static void SwapRows(double[,] m, int r1, int r2)
    {
        for (int c = 0; c < m.GetLength(1); c++)
            (m[r1, c], m[r2, c]) = (m[r2, c], m[r1, c]);
    }
}
