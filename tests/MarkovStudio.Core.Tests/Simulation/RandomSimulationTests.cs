using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Simulation;
using MarkovStudio.Validation;

namespace MarkovStudio.Tests.Simulation;

public class RandomSimulationTests
{
    [Theory]
    [InlineData(0.0, 0)]
    [InlineData(0.199, 0)]
    [InlineData(0.2, 2)]      // index 1 has probability 0 and must be skipped
    [InlineData(0.999999, 2)]
    public void Sample_UsesInverseCdfAndSkipsZeroProbabilities(double u, int expected)
        => Assert.Equal(expected, RandomSimulation.Sample([0.2, 0.2, 1.0], u));

    [Fact]
    public void Sample_ScalesByRowTotal()
    {
        // A row summing to 1 − 1e-10 (accepted by the validator) must not over-select the last state.
        // State 0's exact share is 0.5 / (1 − 1e-10), marginally above one half.
        double[] cumulative = [0.5, 1 - 1e-10];
        Assert.Equal(0, RandomSimulation.Sample(cumulative, 0.5));
        Assert.Equal(1, RandomSimulation.Sample(cumulative, 0.5000001));
        Assert.Equal(1, RandomSimulation.Sample(cumulative, 0.9999999999999999));
    }

    [Fact]
    public void GeneratePath_HasStepsPlusOneStatesAndOnlyAllowedTransitions()
    {
        var chain = MarkovChain.Create("cycle", ["A", "B", "C"],
            new double[,] { { 0, 1, 0 }, { 0, 0, 1 }, { 1, 0, 0 } }, [1, 0, 0]);
        var path = RandomSimulation.FromChain(chain, seed: 1).GeneratePath(7);

        Assert.Equal(new[] { 0, 1, 2, 0, 1, 2, 0, 1 }, path);
    }

    [Fact]
    public void SameSeed_GivesSamePath()
    {
        var chain = ExampleChains.Weather();
        var a = RandomSimulation.FromChain(chain, seed: 42).GeneratePath(50);
        var b = RandomSimulation.FromChain(chain, seed: 42).GeneratePath(50);
        Assert.Equal(a, b);
    }

    [Fact]
    public void ZeroProbabilityTransitions_NeverOccur()
    {
        var chain = MarkovChain.Create("t", ["A", "B", "C"],
            new double[,] { { 0.5, 0.5, 0 }, { 0.5, 0.5, 0 }, { 0, 0, 1 } }, [1, 0, 0]);
        var result = RandomSimulation.FromChain(chain, seed: 3).Run(500, 30);
        Assert.Equal(0, result.VisitCounts[2]);
    }

    [Fact]
    public void FinalStateFrequencies_MatchTheoryWithinConfidenceIntervals()
    {
        var result = RandomSimulation.FromChain(ExampleChains.Weather(), seed: 2024).Run(runs: 20_000, steps: 5);
        var comparison = result.CompareFinalStates();

        Assert.Equal(20_000, comparison.Total);
        Assert.Equal(20_000 * 6L, result.VisitCounts.Sum());
        Assert.True(comparison.TotalVariationDistance < 0.02);
        Assert.NotNull(comparison.ChiSquare);
        Assert.True(comparison.ChiSquare!.PValue > 0.001, $"p = {comparison.ChiSquare.PValue}");
        Assert.True(comparison.ChiSquare.IsReliable);
        Assert.Equal(2, comparison.ChiSquare.DegreesOfFreedom);
    }

    [Fact]
    public void Occupancy_MatchesMeanOfDistributions()
    {
        var result = RandomSimulation.FromChain(ExampleChains.Weather(), seed: 7).Run(runs: 5_000, steps: 40);
        var comparison = result.CompareOccupancy();

        Assert.Null(comparison.ChiSquare); // dependent samples: no χ² test
        Assert.All(comparison.Rows, r => Assert.Null(r.WithinRange));
        Assert.True(comparison.TotalVariationDistance < 0.02);
        Assert.Equal(1.0, result.ExpectedOccupancy.Sum, 12);
    }

    [Fact]
    public void ExpectedFinal_IsPiN()
    {
        var result = RandomSimulation.FromChain(ExampleChains.Weather(), seed: 1).Run(1, 2);
        Assert.Equal(0.57, result.ExpectedFinal[0], 12);
        Assert.Equal(3, result.FirstPath.Length);
    }

    [Fact]
    public void Run_RejectsTooMuchWorkAndBadArguments()
    {
        var simulation = RandomSimulation.FromChain(ExampleChains.Weather(), seed: 1);
        Assert.Throws<ArgumentOutOfRangeException>(() => simulation.Run(0, 10));
        Assert.Throws<ArgumentOutOfRangeException>(() => simulation.Run(10, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => simulation.Run(1_000_000, 100));
    }

    [Fact]
    public void Run_CanBeCancelled()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var simulation = RandomSimulation.FromChain(ExampleChains.Weather(), seed: 1);
        Assert.Throws<OperationCanceledException>(() => simulation.Run(1000, 10, cancellationToken: cts.Token));
    }

    [Fact]
    public void Run_ReportsProgressUpToRunCount()
    {
        var reports = new List<int>();
        var progress = new SynchronousProgress(reports.Add);
        RandomSimulation.FromChain(ExampleChains.Weather(), seed: 1).Run(250, 3, progress);
        Assert.Equal(250, reports[^1]);
        Assert.True(reports.Count <= 260);
    }

    [Fact]
    public void FromChain_RejectsInvalidChain()
    {
        var chain = ExampleChains.Weather();
        chain.SetInitialDistribution([0.5, 0.5, 0.5]);
        Assert.Throws<MarkovChainValidationException>(() => RandomSimulation.FromChain(chain));
    }

    /// <summary>IProgress that reports immediately (Progress&lt;T&gt; posts asynchronously).</summary>
    private sealed class SynchronousProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}

public class FrequencyComparisonTests
{
    [Fact]
    public void Rows_ContainFrequenciesDifferencesAndRanges()
    {
        var comparison = FrequencyComparison.Create([60, 40], new ProbabilityDistribution([0.5, 0.5]), samplesAreIndependent: true);

        var first = comparison.Rows[0];
        Assert.Equal(0.6, first.ObservedFrequency, 12);
        Assert.Equal(0.1, first.Difference, 12);
        double halfWidth = Statistics.Z95 * Math.Sqrt(0.25 / 100);
        Assert.Equal(0.5 - halfWidth, first.AcceptanceLow!.Value, 12);
        Assert.False(first.WithinRange);        // 0.6 is outside 0.5 ± 0.098
        Assert.Equal(0.1, comparison.TotalVariationDistance, 12);

        // χ² = (60−50)²/50 + (40−50)²/50 = 4, df = 1, p ≈ 0.0455
        Assert.Equal(4.0, comparison.ChiSquare!.Statistic, 12);
        Assert.Equal(0.0455, comparison.ChiSquare.PValue, 4);
    }

    [Fact]
    public void ObservingAnImpossibleState_GivesInfiniteStatistic()
    {
        var comparison = FrequencyComparison.Create([9, 1], new ProbabilityDistribution([1.0, 0.0]), samplesAreIndependent: true);
        Assert.Null(comparison.ChiSquare); // only one possible state → no test
        Assert.False(comparison.Rows[1].WithinRange);

        var three = FrequencyComparison.Create([5, 4, 1], new ProbabilityDistribution([0.5, 0.5, 0.0]), true);
        Assert.True(double.IsPositiveInfinity(three.ChiSquare!.Statistic));
        Assert.Equal(0, three.ChiSquare.PValue);
    }

    [Fact]
    public void SmallExpectedCounts_AreFlaggedUnreliable()
    {
        var comparison = FrequencyComparison.Create([3, 7], new ProbabilityDistribution([0.3, 0.7]), true);
        Assert.False(comparison.ChiSquare!.IsReliable);
    }

    [Fact]
    public void Create_RejectsEmptyOrMismatchedInput()
    {
        Assert.Throws<ArgumentException>(() => FrequencyComparison.Create([0, 0], ProbabilityDistribution.Uniform(2), true));
        Assert.Throws<ArgumentException>(() => FrequencyComparison.Create([1], ProbabilityDistribution.Uniform(2), true));
    }
}

public class StatisticsTests
{
    [Theory]
    [InlineData(3.841458820694124, 1, 0.05)]
    [InlineData(5.991464547107979, 2, 0.05)]
    [InlineData(18.307038053275146, 10, 0.05)]
    [InlineData(6.634896601021214, 1, 0.01)]
    [InlineData(2.0, 2, 0.36787944117144233)]   // df = 2: p = e^(−x/2)
    [InlineData(0.0, 3, 1.0)]
    public void ChiSquareUpperTail_MatchesTables(double statistic, int df, double expected)
        => Assert.Equal(expected, Statistics.ChiSquareUpperTail(statistic, df), 9);

    [Theory]
    [InlineData(1, 0)]
    [InlineData(5, 3.1780538303479458)]        // ln 4!
    [InlineData(0.5, 0.5723649429247001)]      // ln √π
    [InlineData(100, 359.13420536957540)]
    public void LogGamma_MatchesKnownValues(double x, double expected)
        => Assert.Equal(expected, Statistics.LogGamma(x), 9);

    [Fact]
    public void ChiSquareUpperTail_HandlesExtremes()
    {
        Assert.Equal(0, Statistics.ChiSquareUpperTail(double.PositiveInfinity, 3));
        Assert.True(Statistics.ChiSquareUpperTail(500, 2) < 1e-100);
        Assert.Throws<ArgumentOutOfRangeException>(() => Statistics.ChiSquareUpperTail(1, 0));
    }
}
