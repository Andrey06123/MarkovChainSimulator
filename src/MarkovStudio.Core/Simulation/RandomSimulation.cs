using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Simulation;

/// <summary>
/// Monte Carlo simulation: generates random paths X(0), X(1), …, X(n) of the Markov chain.
/// </summary>
/// <remarks>
/// <para>
/// Sampling uses the inverse-CDF method. For a probability vector p the cumulative sums
/// c(i) = p(0) + … + p(i) split [0, Σp) into intervals of length p(i); a uniform random number u
/// falls into interval i with probability p(i). X(0) is drawn from π(0), and X(t+1) from row X(t)
/// of P. Cumulative rows are precomputed and searched with binary search (O(log k) per step).
/// </para>
/// <para>
/// u is scaled by the row's actual sum, so rows that sum to 1 only within the validator's tolerance
/// are sampled in their exact relative proportions instead of biasing the last state. States with
/// probability 0 are never selected.
/// </para>
/// <para>
/// The simulator works on a snapshot of the chain and is not thread-safe; use one instance per thread.
/// A fixed <c>seed</c> makes every result reproducible.
/// </para>
/// </remarks>
public sealed class RandomSimulation
{
    /// <summary>Upper bound on runs × (steps + 1), to keep a single request bounded in time.</summary>
    public const long MaxTotalStates = 50_000_000;

    private readonly TransitionMatrix _matrix;
    private readonly ProbabilityDistribution _initial;
    private readonly double[][] _cumulativeRows;
    private readonly double[] _cumulativeInitial;
    private readonly Random _random;

    /// <summary>Creates a simulator for an explicit matrix and initial distribution.</summary>
    /// <param name="matrix">Transition matrix P (copied).</param>
    /// <param name="initial">Initial distribution π(0).</param>
    /// <param name="seed">Optional seed for reproducible results.</param>
    public RandomSimulation(TransitionMatrix matrix, ProbabilityDistribution initial, int? seed = null)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(initial);
        if (matrix.Size != initial.Count)
            throw new ArgumentException($"π(0) has {initial.Count} entries but P is {matrix.Size}×{matrix.Size}.", nameof(initial));

        _matrix = matrix.Clone();
        _initial = initial;
        _cumulativeRows = Enumerable.Range(0, matrix.Size).Select(i => Cumulative(matrix.GetRow(i))).ToArray();
        _cumulativeInitial = Cumulative(initial.ToArray());
        _random = seed is int s ? new Random(s) : new Random();
    }

    /// <summary>Creates a simulator from a chain after validating it.</summary>
    /// <exception cref="MarkovChainValidationException">The chain is not valid.</exception>
    public static RandomSimulation FromChain(MarkovChain chain, int? seed = null, MarkovChainValidator? validator = null)
    {
        ArgumentNullException.ThrowIfNull(chain);
        (validator ?? MarkovChainValidator.Default).Validate(chain).ThrowIfInvalid();
        return new RandomSimulation(chain.GetTransitionMatrix(), chain.GetInitialDistribution(), seed);
    }

    /// <summary>Number of states.</summary>
    public int StateCount => _matrix.Size;

    /// <summary>Draws X(0) from π(0).</summary>
    public int SampleInitialState() => Sample(_cumulativeInitial, _random.NextDouble());

    /// <summary>Draws X(t+1) given X(t) = <paramref name="current"/>, using row <paramref name="current"/> of P.</summary>
    public int SampleNextState(int current)
    {
        if ((uint)current >= (uint)StateCount)
            throw new ArgumentOutOfRangeException(nameof(current), current, $"State index must be between 0 and {StateCount - 1}.");
        return Sample(_cumulativeRows[current], _random.NextDouble());
    }

    /// <summary>Generates one path X(0), …, X(<paramref name="steps"/>) (steps + 1 state indices).</summary>
    public int[] GeneratePath(int steps)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        var path = new int[steps + 1];
        path[0] = SampleInitialState();
        for (int t = 1; t <= steps; t++)
            path[t] = SampleNextState(path[t - 1]);
        return path;
    }

    /// <summary>
    /// Runs <paramref name="runs"/> independent paths of <paramref name="steps"/> steps and counts
    /// (a) the state each path ends in and (b) every state visited along every path.
    /// </summary>
    /// <param name="runs">Number of independent paths (≥ 1).</param>
    /// <param name="steps">Transitions per path (≥ 0).</param>
    /// <param name="progress">Receives the number of completed runs (throttled to about 100 reports).</param>
    /// <param name="cancellationToken">Cancels the run; <see cref="OperationCanceledException"/> is thrown.</param>
    public RandomSimulationResult Run(int runs, int steps, IProgress<int>? progress = null, CancellationToken cancellationToken = default)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(runs);
        ArgumentOutOfRangeException.ThrowIfNegative(steps);
        if ((long)runs * (steps + 1L) > MaxTotalStates)
            throw new ArgumentOutOfRangeException(nameof(runs),
                $"runs × (steps + 1) must not exceed {MaxTotalStates:N0}; reduce the number of runs or steps.");

        var finalCounts = new long[StateCount];
        var visitCounts = new long[StateCount];
        int[]? firstPath = null;
        int reportEvery = Math.Max(1, runs / 100);

        for (int run = 0; run < runs; run++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            int state = SampleInitialState();
            visitCounts[state]++;
            if (run == 0)
            {
                firstPath = new int[steps + 1];
                firstPath[0] = state;
            }

            for (int t = 1; t <= steps; t++)
            {
                state = Sample(_cumulativeRows[state], _random.NextDouble());
                visitCounts[state]++;
                if (run == 0) firstPath![t] = state;
            }
            finalCounts[state]++;

            if ((run + 1) % reportEvery == 0 || run + 1 == runs)
                progress?.Report(run + 1);
        }

        // Theoretical counterparts: π(n) for the final state, and the average of π(0..n) for
        // the fraction of time spent in each state.
        var history = MatrixOperations.Evolve(_initial, _matrix, steps);
        var meanOccupancy = new double[StateCount];
        for (int i = 0; i < StateCount; i++)
            meanOccupancy[i] = NumericSum.CompensatedSequence(history.Select(d => d[i])) / history.Count;

        return new RandomSimulationResult(runs, steps, finalCounts, visitCounts, firstPath!,
            history[^1], new ProbabilityDistribution(meanOccupancy));
    }

    /// <summary>
    /// Inverse-CDF sampling: returns the first index i with cumulative[i] &gt; u · total, where total is
    /// the last cumulative value. Zero-probability entries have empty intervals and are never returned.
    /// </summary>
    internal static int Sample(double[] cumulative, double u)
    {
        double target = u * cumulative[^1];
        int low = 0, high = cumulative.Length - 1;
        while (low < high)
        {
            int mid = (low + high) >>> 1;
            if (cumulative[mid] > target) high = mid;
            else low = mid + 1;
        }

        // Guard against floating-point edge cases (target == total): step back to a positive-probability state.
        while (low > 0 && cumulative[low] == cumulative[low - 1]) low--;
        return low;
    }

    private static double[] Cumulative(double[] probabilities)
    {
        var cumulative = new double[probabilities.Length];
        double sum = 0;
        for (int i = 0; i < probabilities.Length; i++)
        {
            sum += Math.Max(0, probabilities[i]); // tolerated rounding negatives (≥ −1e-9) count as 0
            cumulative[i] = sum;
        }
        return cumulative;
    }
}

/// <summary>Counts collected by <see cref="RandomSimulation.Run"/> together with their theoretical values.</summary>
/// <param name="Runs">Number of independent paths.</param>
/// <param name="Steps">Transitions per path.</param>
/// <param name="FinalStateCounts">How many paths ended in each state (an independent sample of X(n)).</param>
/// <param name="VisitCounts">How often each state was occupied over all steps 0..n of all paths.</param>
/// <param name="FirstPath">The first generated path, as an example sequence.</param>
/// <param name="ExpectedFinal">Theoretical distribution of X(n): π(n) = π(0) × Pⁿ.</param>
/// <param name="ExpectedOccupancy">Theoretical fraction of time in each state: (1 / (n+1)) Σₖ π(k).</param>
public sealed record RandomSimulationResult(
    int Runs,
    int Steps,
    long[] FinalStateCounts,
    long[] VisitCounts,
    int[] FirstPath,
    ProbabilityDistribution ExpectedFinal,
    ProbabilityDistribution ExpectedOccupancy)
{
    /// <summary>Compares the final-state frequencies with π(n); the runs are independent, so a χ² test applies.</summary>
    public FrequencyComparison CompareFinalStates()
        => FrequencyComparison.Create(FinalStateCounts, ExpectedFinal, samplesAreIndependent: true);

    /// <summary>
    /// Compares time-in-state frequencies with the mean of π(0..n). Successive states of a path are
    /// dependent, so confidence intervals and the χ² test are not reported.
    /// </summary>
    public FrequencyComparison CompareOccupancy()
        => FrequencyComparison.Create(VisitCounts, ExpectedOccupancy, samplesAreIndependent: false);
}
