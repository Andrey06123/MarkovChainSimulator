using MarkovStudio.Data;
using MarkovStudio.Examples;
using MarkovStudio.Models;

namespace MarkovStudio.Tests.Data;

public class MatrixOperationsTests
{
    private const int Precision = 12;

    private static TransitionMatrix WeatherMatrix() => ExampleChains.Weather().GetTransitionMatrix();

    /// <summary>Exact stationary distribution of the weather chain, solved by hand: (27, 19, 12) / 58.</summary>
    private static readonly double[] WeatherStationary = [27.0 / 58, 19.0 / 58, 12.0 / 58];

    [Fact]
    public void Multiply_ComputesKnownTwoStepMatrix()
    {
        var p = WeatherMatrix();
        var p2 = MatrixOperations.Multiply(p, p);

        // Row Sunny: (0.7, 0.2, 0.1) × P
        Assert.Equal(0.57, p2[0, 0], Precision);
        Assert.Equal(0.27, p2[0, 1], Precision);
        Assert.Equal(0.16, p2[0, 2], Precision);
    }

    [Fact]
    public void Multiply_DoesNotModifyInputs()
    {
        var p = WeatherMatrix();
        var before = p.ToArray();
        MatrixOperations.Multiply(p, p);
        Assert.Equal(before, p.ToArray());
    }

    [Fact]
    public void Multiply_ByIdentity_ReturnsSameMatrix()
    {
        var p = WeatherMatrix();
        var product = MatrixOperations.Multiply(p, TransitionMatrix.Identity(3));
        Assert.Equal(0.0, MatrixOperations.MaxAbsoluteDifference(p, product));
    }

    [Fact]
    public void Multiply_RejectsDifferentSizes()
        => Assert.Throws<ArgumentException>(() => MatrixOperations.Multiply(new TransitionMatrix(2), new TransitionMatrix(3)));

    [Fact]
    public void VectorTimesMatrix_GivesNextDistribution()
    {
        var next = MatrixOperations.Multiply(ProbabilityDistribution.PointMass(3, 0), WeatherMatrix());
        Assert.Equal(new[] { 0.70, 0.20, 0.10 }, next);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(7)]
    [InlineData(16)]
    public void Power_MatchesRepeatedMultiplication(int n)
    {
        var p = WeatherMatrix();
        var expected = TransitionMatrix.Identity(3);
        for (int i = 0; i < n; i++) expected = MatrixOperations.Multiply(expected, p);

        Assert.True(MatrixOperations.MaxAbsoluteDifference(expected, MatrixOperations.Power(p, n)) < 1e-14);
    }

    [Fact]
    public void Power_RejectsNegativeExponent()
        => Assert.Throws<ArgumentOutOfRangeException>(() => MatrixOperations.Power(WeatherMatrix(), -1));

    [Fact]
    public void Power_PreservesStochasticRows()
    {
        var p1000 = MatrixOperations.Power(WeatherMatrix(), 1000);
        for (int i = 0; i < 3; i++)
            Assert.Equal(1.0, p1000.RowSum(i), Precision);
    }

    [Fact]
    public void HighPower_ConvergesToStationaryDistributionInEveryRow()
    {
        // The weather chain is irreducible and aperiodic, so every row of Pⁿ → π.
        var p200 = MatrixOperations.Power(WeatherMatrix(), 200);
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
                Assert.Equal(WeatherStationary[j], p200[i, j], Precision);
    }

    [Fact]
    public void DistributionAfter_EqualsInitialTimesPower()
    {
        var p = WeatherMatrix();
        var pi0 = new ProbabilityDistribution([0.2, 0.5, 0.3]);

        var viaSteps = MatrixOperations.DistributionAfter(pi0, p, 9);
        var viaPower = MatrixOperations.Multiply(pi0, MatrixOperations.Power(p, 9));

        Assert.True(viaSteps.TotalVariationDistance(viaPower) < 1e-14);
    }

    [Fact]
    public void Evolve_ReturnsInitialPlusOneEntryPerStep()
    {
        var pi0 = ProbabilityDistribution.PointMass(3, 0);
        var history = MatrixOperations.Evolve(pi0, WeatherMatrix(), 5);

        Assert.Equal(6, history.Count);
        Assert.Same(pi0, history[0]);
        Assert.Equal(new[] { 0.57, 0.27, 0.16 }, history[2].Select(x => Math.Round(x, Precision)));
        Assert.All(history, d => Assert.True(d.IsValid()));
    }

    [Fact]
    public void StationaryDistribution_IsFixedPoint()
    {
        var pi = new ProbabilityDistribution(WeatherStationary);
        var next = MatrixOperations.Multiply(pi, WeatherMatrix());
        Assert.True(pi.TotalVariationDistance(next) < 1e-15);
    }

    [Fact]
    public void Transpose_SwapsIndices()
    {
        var p = WeatherMatrix();
        var t = MatrixOperations.Transpose(p);
        Assert.Equal(p[0, 2], t[2, 0]);
        Assert.Equal(p.GetColumn(1), t.GetRow(1));
    }

    [Fact]
    public void EmptyMatrix_IsHandled()
    {
        var empty = new TransitionMatrix(0);
        Assert.Equal(0, MatrixOperations.Power(empty, 5).Size);
        Assert.Empty(MatrixOperations.Multiply(new ProbabilityDistribution([]), empty));
    }
}
