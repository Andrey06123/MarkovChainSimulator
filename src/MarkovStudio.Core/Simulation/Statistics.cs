namespace MarkovStudio.Simulation;

/// <summary>Small numerical statistics toolkit (no external dependencies).</summary>
public static class Statistics
{
    /// <summary>z value of the two-sided 95 % normal interval.</summary>
    public const double Z95 = 1.959963984540054;

    /// <summary>
    /// Upper tail probability P(X ≥ <paramref name="statistic"/>) of a χ² distribution with
    /// <paramref name="degreesOfFreedom"/> degrees of freedom, i.e. the p-value of a χ² test.
    /// </summary>
    /// <remarks>Computed as the regularised upper incomplete gamma function Q(k/2, x/2).</remarks>
    public static double ChiSquareUpperTail(double statistic, int degreesOfFreedom)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degreesOfFreedom);
        if (double.IsNaN(statistic)) return double.NaN;
        if (double.IsPositiveInfinity(statistic)) return 0;
        if (statistic <= 0) return 1;
        return RegularizedGammaQ(degreesOfFreedom / 2.0, statistic / 2.0);
    }

    /// <summary>Regularised upper incomplete gamma function Q(a, x) = Γ(a, x) / Γ(a).</summary>
    /// <remarks>
    /// Uses the power series for x &lt; a + 1 and Lentz's continued fraction otherwise; both converge
    /// quickly in their regions (Numerical Recipes, §6.2).
    /// </remarks>
    public static double RegularizedGammaQ(double a, double x)
    {
        if (!(a > 0)) throw new ArgumentOutOfRangeException(nameof(a), a, "a must be positive.");
        if (x < 0) throw new ArgumentOutOfRangeException(nameof(x), x, "x must be non-negative.");
        if (x == 0) return 1;
        return x < a + 1 ? 1 - LowerSeries(a, x) : UpperContinuedFraction(a, x);
    }

    /// <summary>ln Γ(x) for x &gt; 0 (Lanczos approximation, g = 7, about 15 significant digits).</summary>
    public static double LogGamma(double x)
    {
        if (!(x > 0)) throw new ArgumentOutOfRangeException(nameof(x), x, "x must be positive.");
        if (x < 0.5)
            return Math.Log(Math.PI / Math.Sin(Math.PI * x)) - LogGamma(1 - x); // reflection formula

        ReadOnlySpan<double> coefficients =
        [
            0.99999999999980993, 676.5203681218851, -1259.1392167224028, 771.32342877765313,
            -176.61502916214059, 12.507343278686905, -0.13857109526572012, 9.9843695780195716e-6,
            1.5056327351493116e-7,
        ];
        x -= 1;
        double sum = coefficients[0];
        for (int i = 1; i < coefficients.Length; i++)
            sum += coefficients[i] / (x + i);
        double t = x + 7.5;
        return 0.5 * Math.Log(2 * Math.PI) + (x + 0.5) * Math.Log(t) - t + Math.Log(sum);
    }

    private static double LowerSeries(double a, double x)
    {
        double term = 1.0 / a, sum = term, ap = a;
        for (int n = 0; n < 10_000; n++)
        {
            ap += 1;
            term *= x / ap;
            sum += term;
            if (Math.Abs(term) < Math.Abs(sum) * 1e-16) break;
        }
        return sum * Math.Exp(-x + a * Math.Log(x) - LogGamma(a));
    }

    private static double UpperContinuedFraction(double a, double x)
    {
        const double tiny = 1e-300;
        double b = x + 1 - a, c = 1 / tiny, d = 1 / b, h = d;
        for (int i = 1; i < 10_000; i++)
        {
            double an = -i * (i - a);
            b += 2;
            d = an * d + b;
            if (Math.Abs(d) < tiny) d = tiny;
            c = b + an / c;
            if (Math.Abs(c) < tiny) c = tiny;
            d = 1 / d;
            double delta = d * c;
            h *= delta;
            if (Math.Abs(delta - 1) < 1e-16) break;
        }
        return Math.Exp(-x + a * Math.Log(x) - LogGamma(a)) * h;
    }
}
