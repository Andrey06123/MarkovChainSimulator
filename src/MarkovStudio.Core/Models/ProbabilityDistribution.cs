using System.Collections;
using MarkovStudio.Data;

namespace MarkovStudio.Models;

/// <summary>
/// An immutable row vector π = (π₀, …, πₙ₋₁) of probabilities over the states of a chain.
/// </summary>
/// <remarks>
/// Used both for the initial distribution π(0) and for computed results such as π(n) or the
/// stationary distribution. Like the transition matrix, it does not refuse "invalid" values;
/// <see cref="IsValid"/> and the validator report problems.
/// </remarks>
public sealed class ProbabilityDistribution : IReadOnlyList<double>
{
    private readonly double[] _probabilities;

    /// <summary>Creates a distribution by copying <paramref name="probabilities"/>.</summary>
    public ProbabilityDistribution(IEnumerable<double> probabilities)
    {
        ArgumentNullException.ThrowIfNull(probabilities);
        _probabilities = probabilities.ToArray();
    }

    /// <summary>The uniform distribution: each of <paramref name="count"/> states has probability 1/count.</summary>
    public static ProbabilityDistribution Uniform(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        return new ProbabilityDistribution(Enumerable.Repeat(1.0 / count, count));
    }

    /// <summary>A degenerate distribution: the chain starts in state <paramref name="index"/> with certainty.</summary>
    public static ProbabilityDistribution PointMass(int count, int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(count);
        if ((uint)index >= (uint)count)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Index must be between 0 and {count - 1}.");

        var values = new double[count];
        values[index] = 1.0;
        return new ProbabilityDistribution(values);
    }

    /// <summary>Number of states covered by the distribution.</summary>
    public int Count => _probabilities.Length;

    /// <summary>Probability of the state at <paramref name="index"/>.</summary>
    public double this[int index] => _probabilities[index];

    /// <summary>Σ πᵢ, computed with compensated summation.</summary>
    public double Sum => NumericSum.Compensated(_probabilities);

    /// <summary>
    /// True when every entry is a finite number in [0, 1] and the entries sum to 1 within
    /// <paramref name="tolerance"/>.
    /// </summary>
    public bool IsValid(double tolerance = 1e-9)
        => Count > 0
           && _probabilities.All(p => double.IsFinite(p) && p >= -tolerance && p <= 1 + tolerance)
           && Math.Abs(Sum - 1.0) <= tolerance;

    /// <summary>Index of the most probable state (the first one in case of ties), or -1 if empty.</summary>
    public int MostLikelyIndex()
    {
        if (Count == 0) return -1;
        int best = 0;
        for (int i = 1; i < Count; i++)
            if (_probabilities[i] > _probabilities[best]) best = i;
        return best;
    }

    /// <summary>
    /// Total variation distance ½ Σ |πᵢ − σᵢ|; the standard measure of how far apart two
    /// distributions are, used later for convergence checks.
    /// </summary>
    public double TotalVariationDistance(ProbabilityDistribution other)
    {
        ArgumentNullException.ThrowIfNull(other);
        if (other.Count != Count)
            throw new ArgumentException("Distributions must cover the same number of states.", nameof(other));

        var differences = new double[Count];
        for (int i = 0; i < Count; i++)
            differences[i] = Math.Abs(_probabilities[i] - other._probabilities[i]);
        return 0.5 * NumericSum.Compensated(differences);
    }

    /// <summary>Returns a copy of the probabilities as an array.</summary>
    public double[] ToArray() => (double[])_probabilities.Clone();

    /// <inheritdoc />
    public IEnumerator<double> GetEnumerator() => ((IEnumerable<double>)_probabilities).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <inheritdoc />
    public override string ToString()
        => "(" + string.Join(", ", _probabilities.Select(p => p.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture))) + ")";
}
