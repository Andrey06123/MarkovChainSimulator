using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Simulation;

/// <summary>
/// Deterministic ("mathematical") simulation: evolves the probability distribution
/// π(n) = π(0) × Pⁿ one step at a time and keeps the full history π(0), π(1), …, π(n).
/// </summary>
/// <remarks>
/// <para>
/// Each step computes π(n+1) = π(n) × P, which is mathematically identical to π(0) × Pⁿ⁺¹ but
/// costs O(k²) per step for k states instead of a matrix power. <see cref="ComputeDirect"/>
/// evaluates π(0) × Pⁿ explicitly so the two methods can be cross-checked.
/// </para>
/// <para>
/// The simulator works on a private copy of P and π(0) taken when it is created, so later edits
/// to the chain cannot corrupt a running simulation; the UI creates a new simulator instead.
/// </para>
/// </remarks>
public sealed class MarkovChainSimulator
{
    /// <summary>Total variation change below which the distribution is considered to have stopped changing.</summary>
    public const double DefaultStabilityThreshold = 1e-10;

    /// <summary>Upper bound on the history length, to keep memory use predictable.</summary>
    public const int MaxSteps = 1_000_000;

    private readonly TransitionMatrix _matrix;
    private readonly List<ProbabilityDistribution> _history;

    /// <summary>Creates a simulator for an explicit matrix and initial distribution.</summary>
    /// <exception cref="ArgumentException">Dimensions do not match.</exception>
    public MarkovChainSimulator(TransitionMatrix matrix, ProbabilityDistribution initial)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(initial);
        if (matrix.Size != initial.Count)
            throw new ArgumentException($"π(0) has {initial.Count} entries but P is {matrix.Size}×{matrix.Size}.", nameof(initial));

        _matrix = matrix.Clone();
        _history = [initial];
    }

    /// <summary>
    /// Creates a simulator from a chain after validating it.
    /// </summary>
    /// <exception cref="MarkovChainValidationException">The chain is not valid.</exception>
    public static MarkovChainSimulator FromChain(MarkovChain chain, MarkovChainValidator? validator = null)
    {
        ArgumentNullException.ThrowIfNull(chain);
        (validator ?? MarkovChainValidator.Default).Validate(chain).ThrowIfInvalid();
        return new MarkovChainSimulator(chain.GetTransitionMatrix(), chain.GetInitialDistribution());
    }

    /// <summary>Number of states.</summary>
    public int StateCount => _matrix.Size;

    /// <summary>π(0), π(1), …, π(<see cref="CurrentStep"/>).</summary>
    public IReadOnlyList<ProbabilityDistribution> History => _history;

    /// <summary>The number of transitions simulated so far (n).</summary>
    public int CurrentStep => _history.Count - 1;

    /// <summary>π(n) for the current step.</summary>
    public ProbabilityDistribution Current => _history[^1];

    /// <summary>The initial distribution π(0).</summary>
    public ProbabilityDistribution Initial => _history[0];

    /// <summary>Advances one step: π(n+1) = π(n) × P.</summary>
    public ProbabilityDistribution Step()
    {
        if (CurrentStep >= MaxSteps)
            throw new InvalidOperationException($"The simulation is limited to {MaxSteps:N0} steps.");

        var next = MatrixOperations.Multiply(Current, _matrix);
        _history.Add(next);
        return next;
    }

    /// <summary>Advances <paramref name="steps"/> steps.</summary>
    public void Run(int steps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        if ((long)CurrentStep + steps > MaxSteps)
            throw new ArgumentOutOfRangeException(nameof(steps), steps,
                $"Running {steps:N0} more steps would exceed the limit of {MaxSteps:N0} steps.");

        for (int i = 0; i < steps; i++)
            _history.Add(MatrixOperations.Multiply(_history[^1], _matrix));
    }

    /// <summary>Discards all steps and returns to π(0).</summary>
    public void Reset()
    {
        var initial = _history[0];
        _history.Clear();
        _history.Add(initial);
    }

    /// <summary>
    /// Total variation distance between π(<paramref name="step"/>) and π(step − 1), i.e. how much
    /// the distribution changed in that step; NaN for step 0.
    /// </summary>
    public double ChangeAt(int step)
    {
        if (step < 0 || step > CurrentStep)
            throw new ArgumentOutOfRangeException(nameof(step), step, $"Step must be between 0 and {CurrentStep}.");
        return step == 0 ? double.NaN : _history[step].TotalVariationDistance(_history[step - 1]);
    }

    /// <summary>
    /// The earliest step k such that every later step changed the distribution by at most
    /// <paramref name="threshold"/> (in total variation), or null if the last step still changed it more.
    /// </summary>
    /// <remarks>
    /// This only describes the steps computed so far. A small change is evidence of convergence,
    /// not proof; a periodic chain, for example, keeps oscillating and never becomes stable.
    /// </remarks>
    public int? StableSince(double threshold = DefaultStabilityThreshold)
    {
        if (CurrentStep == 0 || ChangeAt(CurrentStep) > threshold) return null;

        int k = CurrentStep;
        while (k > 0 && ChangeAt(k) <= threshold) k--;
        return k;
    }

    /// <summary>Computes π(0) × Pⁿ directly with a matrix power (independent of the stored history).</summary>
    public ProbabilityDistribution ComputeDirect(int n)
        => MatrixOperations.Multiply(Initial, MatrixOperations.Power(_matrix, n));
}
