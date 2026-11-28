namespace MarkovStudio.Data;

/// <summary>
/// Numerically careful summation helpers.
/// </summary>
/// <remarks>
/// Probability rows are compared with 1 using a tight tolerance (≈1e-9). Naive left-to-right
/// summation of many small doubles accumulates rounding error, so we use Neumaier's variant
/// of Kahan compensated summation, whose error is essentially independent of the number of terms.
/// </remarks>
public static class NumericSum
{
    /// <summary>Returns the compensated (Neumaier) sum of <paramref name="values"/>.</summary>
    public static double Compensated(ReadOnlySpan<double> values)
    {
        double sum = 0.0;
        double compensation = 0.0;

        foreach (double value in values)
        {
            double t = sum + value;
            // Recover the low-order bits lost in "sum + value".
            if (Math.Abs(sum) >= Math.Abs(value))
                compensation += (sum - t) + value;
            else
                compensation += (value - t) + sum;
            sum = t;
        }

        return sum + compensation;
    }

    /// <summary>Returns the compensated (Neumaier) sum of an array.</summary>
    /// <remarks>Explicit array overload; without it, a double[] argument would be ambiguous.</remarks>
    public static double Compensated(double[] values)
        => Compensated((ReadOnlySpan<double>)values);

    /// <summary>Returns the compensated (Neumaier) sum of an arbitrary sequence.</summary>
    public static double CompensatedSequence(IEnumerable<double> values)
        => Compensated(values as double[] ?? values.ToArray());
}
