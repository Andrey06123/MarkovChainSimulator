using MarkovStudio.Data;
using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Simulation;
using MarkovStudio.Validation;

namespace MarkovStudio.Tests.Simulation;

public class MarkovChainSimulatorTests
{
    private static readonly double[] WeatherStationary = [27.0 / 58, 19.0 / 58, 12.0 / 58];

    [Fact]
    public void StartsAtInitialDistribution()
    {
        var simulator = MarkovChainSimulator.FromChain(ExampleChains.Weather());
        Assert.Equal(0, simulator.CurrentStep);
        Assert.Equal(new[] { 1.0, 0.0, 0.0 }, simulator.Current);
        Assert.True(double.IsNaN(simulator.ChangeAt(0)));
    }

    [Fact]
    public void Step_ComputesKnownValues()
    {
        var simulator = MarkovChainSimulator.FromChain(ExampleChains.Weather());
        Assert.Equal(new[] { 0.7, 0.2, 0.1 }, simulator.Step());
        var second = simulator.Step();
        Assert.Equal(0.57, second[0], 12);
        Assert.Equal(0.27, second[1], 12);
        Assert.Equal(0.16, second[2], 12);
        Assert.Equal(2, simulator.CurrentStep);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(57)]
    public void Iterative_EqualsDirectMatrixPower(int n)
    {
        var simulator = MarkovChainSimulator.FromChain(ExampleChains.Weather());
        simulator.Run(n);
        Assert.True(simulator.Current.TotalVariationDistance(simulator.ComputeDirect(n)) < 1e-14);
    }

    [Fact]
    public void Run_ConvergesToStationaryAndReportsStability()
    {
        var simulator = MarkovChainSimulator.FromChain(ExampleChains.Weather());
        simulator.Run(200);

        for (int i = 0; i < 3; i++)
            Assert.Equal(WeatherStationary[i], simulator.Current[i], 12);
        Assert.True(simulator.Current.IsValid());

        int? since = simulator.StableSince();
        Assert.NotNull(since);
        Assert.InRange(since!.Value, 5, 100);
        Assert.True(simulator.ChangeAt(since.Value) > MarkovChainSimulator.DefaultStabilityThreshold);
    }

    [Fact]
    public void PeriodicChain_NeverBecomesStable()
    {
        // Two states that swap every step: π(n) alternates between (1,0) and (0,1).
        var chain = MarkovChain.Create("flip", ["A", "B"], new double[,] { { 0, 1 }, { 1, 0 } }, [1, 0]);
        var simulator = MarkovChainSimulator.FromChain(chain);
        simulator.Run(101);

        Assert.Equal(new[] { 0.0, 1.0 }, simulator.Current);
        Assert.Null(simulator.StableSince());
        Assert.Equal(1.0, simulator.ChangeAt(101));
    }

    [Fact]
    public void Reset_ReturnsToInitial()
    {
        var simulator = MarkovChainSimulator.FromChain(ExampleChains.Weather());
        simulator.Run(5);
        simulator.Reset();
        Assert.Equal(0, simulator.CurrentStep);
        Assert.Single(simulator.History);
    }

    [Fact]
    public void Simulator_IsIndependentOfLaterChainEdits()
    {
        var chain = ExampleChains.Weather();
        var simulator = MarkovChainSimulator.FromChain(chain);
        chain.SetTransitionProbability(0, 0, 0.0);
        chain.SetTransitionProbability(0, 1, 0.9);

        Assert.Equal(new[] { 0.7, 0.2, 0.1 }, simulator.Step());
    }

    [Fact]
    public void FromChain_RejectsInvalidChain()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 0.5);
        Assert.Throws<MarkovChainValidationException>(() => MarkovChainSimulator.FromChain(chain));
    }

    [Fact]
    public void Run_RejectsNegativeAndTooManySteps()
    {
        var simulator = MarkovChainSimulator.FromChain(ExampleChains.Weather());
        Assert.Throws<ArgumentOutOfRangeException>(() => simulator.Run(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => simulator.Run(MarkovChainSimulator.MaxSteps + 1));
        Assert.Equal(0, simulator.CurrentStep);
    }

    [Fact]
    public void Constructor_RejectsDimensionMismatch()
        => Assert.Throws<ArgumentException>(() =>
            new MarkovChainSimulator(TransitionMatrix.Identity(3), ProbabilityDistribution.Uniform(2)));

    [Fact]
    public void AbsorbingChain_AccumulatesMassInAbsorbingState()
    {
        var chain = MarkovChain.Create("gambler", ["0", "1", "2"],
            new double[,] { { 1, 0, 0 }, { 0.5, 0, 0.5 }, { 0, 0, 1 } }, [0, 1, 0]);
        var simulator = MarkovChainSimulator.FromChain(chain);
        simulator.Run(1);
        Assert.Equal(new[] { 0.5, 0.0, 0.5 }, simulator.Current);
        Assert.Null(simulator.StableSince()); // the only step so far changed π a lot

        simulator.Run(3);                      // nothing moves after step 1
        Assert.Equal(1, simulator.StableSince());
    }
}
