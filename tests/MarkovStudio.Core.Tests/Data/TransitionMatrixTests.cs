using MarkovStudio.Data;
using MarkovStudio.Models;

namespace MarkovStudio.Tests.Data;

public class TransitionMatrixTests
{
    [Fact]
    public void FromArray_RequiresSquareArray()
        => Assert.Throws<ArgumentException>(() => TransitionMatrix.FromArray(new double[2, 3]));

    [Fact]
    public void FromArray_CopiesInput()
    {
        var source = new double[,] { { 0.5, 0.5 }, { 0.0, 1.0 } };
        var matrix = TransitionMatrix.FromArray(source);
        source[0, 0] = 9;

        Assert.Equal(0.5, matrix[0, 0]);
    }

    [Fact]
    public void Indexer_ChecksBounds()
    {
        var matrix = new TransitionMatrix(2);
        Assert.Throws<ArgumentOutOfRangeException>(() => matrix[2, 0]);
        Assert.Throws<ArgumentOutOfRangeException>(() => matrix[0, -1] = 1);
    }

    [Fact]
    public void Identity_HasUnitRowSums()
    {
        var identity = TransitionMatrix.Identity(4);
        for (int i = 0; i < 4; i++)
            Assert.Equal(1.0, identity.RowSum(i));
    }

    [Fact]
    public void InsertAndRemoveState_RoundTrip()
    {
        var original = new double[,] { { 0.1, 0.2, 0.7 }, { 0.3, 0.3, 0.4 }, { 0.5, 0.25, 0.25 } };
        var matrix = TransitionMatrix.FromArray(original);

        matrix.InsertState(1);
        Assert.Equal(4, matrix.Size);
        Assert.Equal(new[] { 0.1, 0.0, 0.2, 0.7 }, matrix.GetRow(0));
        Assert.Equal(new double[4], matrix.GetRow(1));

        matrix.RemoveState(1);
        Assert.Equal(original, matrix.ToArray());
    }

    [Fact]
    public void RowSum_UsesCompensatedSummation()
    {
        // Ten copies of 0.1 sum to 0.9999999999999999 with naive addition.
        var matrix = new TransitionMatrix(10);
        for (int j = 0; j < 10; j++) matrix[0, j] = 0.1;

        Assert.Equal(1.0, matrix.RowSum(0));
    }

    [Fact]
    public void GetColumn_ReturnsIncomingProbabilities()
    {
        var matrix = TransitionMatrix.FromArray(new double[,] { { 0.2, 0.8 }, { 0.6, 0.4 } });
        Assert.Equal(new[] { 0.8, 0.4 }, matrix.GetColumn(1));
    }
}

public class ProbabilityDistributionTests
{
    [Fact]
    public void Uniform_SumsToOne()
    {
        var uniform = ProbabilityDistribution.Uniform(7);
        Assert.True(uniform.IsValid());
        Assert.All(uniform, p => Assert.Equal(1.0 / 7, p, 15));
    }

    [Fact]
    public void PointMass_PutsAllMassOnOneState()
    {
        var pm = ProbabilityDistribution.PointMass(3, 2);
        Assert.Equal(new[] { 0.0, 0.0, 1.0 }, pm);
        Assert.Equal(2, pm.MostLikelyIndex());
    }

    [Theory]
    [InlineData(new[] { 0.5, 0.6 })]          // sums to 1.1
    [InlineData(new[] { 1.2, -0.2 })]         // out of [0, 1]
    [InlineData(new[] { double.NaN, 1.0 })]   // not a number
    [InlineData(new double[0])]               // empty
    public void IsValid_RejectsBadDistributions(double[] values)
        => Assert.False(new ProbabilityDistribution(values).IsValid());

    [Fact]
    public void TotalVariationDistance_IsHalfL1Norm()
    {
        var a = new ProbabilityDistribution([1.0, 0.0]);
        var b = new ProbabilityDistribution([0.25, 0.75]);
        Assert.Equal(0.75, a.TotalVariationDistance(b), 15);
        Assert.Equal(0.0, a.TotalVariationDistance(a));
    }
}
