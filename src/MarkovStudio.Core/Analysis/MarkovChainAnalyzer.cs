using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Analysis;

/// <summary>Results of the n-step analysis.</summary>
/// <param name="Steps">n.</param>
/// <param name="Power">Pⁿ: Pⁿ[i, j] = P(X(n) = j | X(0) = i).</param>
/// <param name="Distribution">π(n) = π(0) × Pⁿ.</param>
public sealed record NStepResult(int Steps, TransitionMatrix Power, ProbabilityDistribution Distribution);

/// <summary>
/// Facade over all analyses of one (validated) snapshot of a chain. Expensive results are computed
/// lazily and cached, so the UI can create one analyzer per chain version and query it freely.
/// </summary>
public sealed class MarkovChainAnalyzer
{
    private readonly Lazy<StateClassification> _classification;
    private readonly Lazy<StationaryResult> _stationary;
    private readonly Lazy<AbsorptionResult> _absorption;

    /// <summary>Validates and snapshots <paramref name="chain"/>.</summary>
    /// <exception cref="MarkovChainValidationException">The chain is not valid.</exception>
    public MarkovChainAnalyzer(MarkovChain chain, MarkovChainValidator? validator = null)
    {
        ArgumentNullException.ThrowIfNull(chain);
        (validator ?? MarkovChainValidator.Default).Validate(chain).ThrowIfInvalid();

        Matrix = chain.GetTransitionMatrix();
        Initial = chain.GetInitialDistribution();
        StateNames = chain.States.Select((s, i) => string.IsNullOrWhiteSpace(s.Name) ? $"#{i + 1}" : s.Name.Trim()).ToList();

        _classification = new Lazy<StateClassification>(() => StateClassifier.Classify(Matrix));
        _stationary = new Lazy<StationaryResult>(() => StationaryDistributionCalculator.Compute(Matrix, Initial, Classification));
        _absorption = new Lazy<AbsorptionResult>(() => AbsorbingStateAnalyzer.Analyze(Matrix, Classification));
    }

    /// <summary>Snapshot of P (do not modify).</summary>
    public TransitionMatrix Matrix { get; }

    /// <summary>Snapshot of π(0).</summary>
    public ProbabilityDistribution Initial { get; }

    /// <summary>State names at the time of the snapshot (blank names replaced by "#k").</summary>
    public IReadOnlyList<string> StateNames { get; }

    /// <summary>Number of states.</summary>
    public int StateCount => Matrix.Size;

    /// <summary>Communicating classes, recurrence/transience and periods.</summary>
    public StateClassification Classification => _classification.Value;

    /// <summary>Stationary distribution(s) and the convergence check from π(0).</summary>
    public StationaryResult Stationary => _stationary.Value;

    /// <summary>Fundamental matrix, absorption probabilities and expected absorption times.</summary>
    public AbsorptionResult Absorption => _absorption.Value;

    /// <summary>Pⁿ and π(n).</summary>
    public NStepResult NStep(int n)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(n);
        var power = MatrixOperations.Power(Matrix, n);
        return new NStepResult(n, power, MatrixOperations.Multiply(Initial, power));
    }

    /// <summary>
    /// Probability of visiting <paramref name="target"/> at least once during steps 0 … n, for every
    /// start state. Computed as P′ⁿ[i, target] where P′ is P with <paramref name="target"/> made
    /// absorbing (once the target is reached, the event has happened and stays happened).
    /// </summary>
    public double[] ProbabilityOfVisitWithin(int n, int target)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(n);
        if ((uint)target >= (uint)StateCount) throw new ArgumentOutOfRangeException(nameof(target));

        var absorbing = Matrix.Clone();
        for (int j = 0; j < StateCount; j++) absorbing[target, j] = j == target ? 1 : 0;
        var power = MatrixOperations.Power(absorbing, n);
        return Enumerable.Range(0, StateCount).Select(i => power[i, target]).ToArray();
    }

    /// <summary>Hitting probabilities and expected hitting times for a target set.</summary>
    public HittingTimeResult HittingTimes(IReadOnlyCollection<int> targets) => HittingTimeCalculator.Compute(Matrix, targets);
}
