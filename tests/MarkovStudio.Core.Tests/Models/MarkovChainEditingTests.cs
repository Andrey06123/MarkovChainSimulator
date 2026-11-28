using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Tests.Models;

public class MarkovChainEditingTests
{
    [Fact]
    public void NormalizeRow_KeepsProportions()
    {
        var chain = MarkovChain.Create("t", ["A", "B", "C"], new double[,] { { 2, 1, 1 }, { 0, 1, 0 }, { 0, 0, 1 } }, [1, 0, 0]);

        Assert.True(chain.TryNormalizeRow(0, out string? error));
        Assert.Null(error);
        Assert.Equal(new[] { 0.5, 0.25, 0.25 }, chain.GetTransitionRow(0));
        Assert.True(MarkovChainValidator.Default.Validate(chain).IsValid);
    }

    [Fact]
    public void NormalizeRow_RaisesSingleChange()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { 3, 1 }, { 0, 1 } }, [1, 0]);
        int notifications = 0;
        chain.Changed += (_, _) => notifications++;

        chain.TryNormalizeRow(0, out _);
        Assert.Equal(1, notifications);
    }

    [Theory]
    [InlineData(0.0, 0.0)]     // sums to zero
    [InlineData(-0.5, 1.5)]    // negative entry
    [InlineData(double.NaN, 1)]
    public void NormalizeRow_RefusesInvalidRows(double a, double b)
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { a, b }, { 0, 1 } }, [1, 0]);

        Assert.False(chain.TryNormalizeRow(0, out string? error));
        Assert.False(string.IsNullOrEmpty(error));
        Assert.Equal(b, chain.GetTransitionProbability(0, 1)); // unchanged
    }

    [Fact]
    public void CompleteRow_PutsRemainderOnDiagonal()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(1, 0, 0.1); // Cloudy: 0.1, 0.4, 0.3

        Assert.True(chain.TryCompleteRowWithSelfLoop(1, out _));
        Assert.Equal(0.6, chain.GetTransitionProbability(1, 1), 12);
        Assert.Equal(1.0, chain.GetTransitionMatrix().RowSum(1), 12);
    }

    [Fact]
    public void CompleteRow_RefusesWhenOthersExceedOne()
    {
        var chain = MarkovChain.Create("t", ["A", "B", "C"], new double[,] { { 0, 0.7, 0.6 }, { 0, 1, 0 }, { 0, 0, 1 } }, [1, 0, 0]);

        Assert.False(chain.TryCompleteRowWithSelfLoop(0, out string? error));
        Assert.Contains("1.3", error);
        Assert.Equal(0, chain.GetTransitionProbability(0, 0));
    }

    [Fact]
    public void CompleteRow_TreatsRoundingNoiseAsZero()
    {
        // Off-diagonal entries sum to 1 + 1e-12: the remainder −1e-12 is rounding noise, so the
        // self-loop becomes exactly 0 instead of a tiny negative number.
        var chain = MarkovChain.Create("t", ["A", "B", "C"], new double[,] { { 0.5, 0.6, 0.4 + 1e-12 }, { 0, 1, 0 }, { 0, 0, 1 } }, [1, 0, 0]);

        Assert.True(chain.TryCompleteRowWithSelfLoop(0, out _));
        Assert.Equal(0.0, chain.GetTransitionProbability(0, 0));
    }

    [Fact]
    public void InitialDistributionHelpers()
    {
        var chain = ExampleChains.Weather();

        chain.SetUniformInitialDistribution();
        Assert.All(chain.GetInitialDistribution(), p => Assert.Equal(1.0 / 3, p, 15));

        chain.SetInitialState(2);
        Assert.Equal(new[] { 0.0, 0.0, 1.0 }, chain.GetInitialDistribution());
    }

    [Fact]
    public void GetPredecessors_ExcludesSelfAndZeroEntries()
    {
        var chain = MarkovChain.Create("t", ["A", "B", "C"], new double[,] { { 0.5, 0.5, 0 }, { 0, 0.5, 0.5 }, { 0, 0, 1 } }, [1, 0, 0]);

        Assert.Equal(new[] { 0 }, chain.GetPredecessors(1));
        Assert.Equal(new[] { 1 }, chain.GetPredecessors(2));
        Assert.Empty(chain.GetPredecessors(0));
    }
}

public class ValidationResultTests
{
    [Fact]
    public void Combine_PutsAdditionalIssuesFirst()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 0.5);
        var baseResult = MarkovChainValidator.Default.Validate(chain);

        var extra = new ValidationIssue(ValidationSeverity.Error, ValidationCode.InvalidNumberText,
            ValidationTarget.TransitionCell, "P(Sunny → Rainy): bad", 0, 2);
        var combined = baseResult.Combine([extra]);

        Assert.Same(extra, combined.Issues[0]);
        Assert.Equal(baseResult.Issues.Count + 1, combined.Issues.Count);
        Assert.Single(combined.ForTransitionCell(0, 2));
    }

    [Fact]
    public void Combine_WithNothing_ReturnsSameInstance()
    {
        var result = MarkovChainValidator.Default.Validate(ExampleChains.Weather());
        Assert.Same(result, result.Combine([]));
    }
}
