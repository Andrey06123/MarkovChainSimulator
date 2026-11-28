using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Tests.Validation;

public class MarkovChainValidatorTests
{
    private static readonly MarkovChainValidator Validator = MarkovChainValidator.Default;

    private static ValidationResult Validate(MarkovChain chain) => Validator.Validate(chain);

    [Fact]
    public void WeatherExample_IsValid()
    {
        var result = Validate(ExampleChains.Weather());
        Assert.True(result.IsValid);
        Assert.Empty(result.Issues);
        Assert.Equal("Valid", result.Summary);
    }

    [Fact]
    public void EmptyChain_IsInvalid()
    {
        var issue = Assert.Single(Validate(new MarkovChain()).Issues);
        Assert.Equal(ValidationCode.NoStates, issue.Code);
    }

    [Fact]
    public void ChainBuiltOnlyWithAddState_IsValid()
    {
        var chain = new MarkovChain();
        chain.AddState("A");
        chain.AddState("B");
        chain.AddState();
        Assert.True(Validate(chain).IsValid);
    }

    [Fact]
    public void RowNotSummingToOne_IsReportedOnThatRowOnly()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(1, 0, 0.2); // Cloudy row: 0.2 + 0.4 + 0.3 = 0.9

        var result = Validate(chain);
        var issue = Assert.Single(result.Errors);
        Assert.Equal(ValidationCode.RowSumNotOne, issue.Code);
        Assert.Equal(ValidationTarget.TransitionRow, issue.Target);
        Assert.Equal(1, issue.Row);
        Assert.Contains("0.1 is missing", issue.Message);
        Assert.Single(result.ForTransitionRow(1));
        Assert.Empty(result.ForTransitionRow(0));
    }

    [Fact]
    public void RowExceedingOne_SaysByHowMuch()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 0.8);
        Assert.Contains("exceeds 1 by 0.1", Assert.Single(Validate(chain).Errors).Message);
    }

    [Fact]
    public void ZeroRow_SuggestsAbsorbingState()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { 0, 0 }, { 0, 1 } }, [0.5, 0.5]);
        var issue = Assert.Single(Validate(chain).Errors);
        Assert.Contains("absorbing", issue.Message);
    }

    [Fact]
    public void RowSumWithinTolerance_IsAccepted()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 0.70 + 5e-10);
        Assert.True(Validate(chain).IsValid);
    }

    [Fact]
    public void ThirdsTypedAsDecimals_AreAccepted()
    {
        double third = 1.0 / 3.0;
        var chain = MarkovChain.Create("t", ["A", "B", "C"],
            new double[,] { { third, third, third }, { 0, 1, 0 }, { 0, 0, 1 } }, [third, third, third]);
        Assert.True(Validate(chain).IsValid);
    }

    [Fact]
    public void OutOfRangeCell_IsErrorAtThatCell()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(2, 0, 1.2);
        chain.SetTransitionProbability(2, 1, -0.5); // row still sums to 1.2 - 0.5 + 0.3 = 1.0

        var result = Validate(chain);
        Assert.Equal(2, result.Errors.Count());
        Assert.Equal(ValidationCode.ProbabilityOutOfRange, Assert.Single(result.ForTransitionCell(2, 0)).Code);
        Assert.Equal(ValidationCode.ProbabilityOutOfRange, Assert.Single(result.ForTransitionCell(2, 1)).Code);
        Assert.Contains("P(Rainy → Sunny) = 1.2", result.ForTransitionCell(2, 0).Single().Message);
        Assert.Empty(result.ForTransitionRow(2));
    }

    [Fact]
    public void TinyNegativeFromRounding_IsOnlyWarning()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { 1 + 1e-12, -1e-12 }, { 0.5, 0.5 } }, [1, 0]);
        var result = Validate(chain);

        Assert.True(result.IsValid);
        Assert.All(result.Issues, i => Assert.Equal(ValidationCode.ProbabilityNearlyInRange, i.Code));
        Assert.Equal(2, result.Warnings.Count());
    }

    [Fact]
    public void NaNCell_IsErrorAndSkipsRowSum()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 1, double.NaN);

        var issue = Assert.Single(Validate(chain).Errors);
        Assert.Equal(ValidationCode.NotFiniteNumber, issue.Code);
        Assert.Equal((0, 1), (issue.Row, issue.Column));
    }

    [Fact]
    public void InitialDistribution_MustSumToOne()
    {
        var chain = ExampleChains.Weather();
        chain.SetInitialDistribution([0.5, 0.2, 0.2]);

        var issue = Assert.Single(Validate(chain).Errors);
        Assert.Equal(ValidationCode.InitialSumNotOne, issue.Code);
        Assert.Single(Validate(chain).ForInitialDistribution());
    }

    [Fact]
    public void InitialProbability_MustBeInRange()
    {
        var chain = ExampleChains.Weather();
        chain.SetInitialDistribution([1.5, -0.5, 0]);

        var result = Validate(chain);
        Assert.Single(result.ForInitialProbability(0));
        Assert.Single(result.ForInitialProbability(1));
        Assert.Empty(result.ForInitialDistribution()); // sum is still exactly 1
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyName_IsError(string name)
    {
        var chain = ExampleChains.Weather();
        chain.RenameState(1, name);

        var issue = Assert.Single(Validate(chain).ForStateName(1));
        Assert.Equal(ValidationCode.EmptyStateName, issue.Code);
        Assert.Equal("State #2 has no name.", issue.Message);
    }

    [Fact]
    public void DuplicateNames_AreCaseInsensitiveAndTrimmed_AndFlagEveryOccurrence()
    {
        var chain = ExampleChains.Weather();
        chain.RenameState(2, " sunny");

        var result = Validate(chain);
        Assert.Contains(result.ForStateName(0), i => i.Code == ValidationCode.DuplicateStateName);
        Assert.Contains(result.ForStateName(2), i => i.Code == ValidationCode.DuplicateStateName);
        Assert.Contains(result.ForStateName(2), i => i.Code == ValidationCode.StateNameWhitespace);
        Assert.Empty(result.ForStateName(1));
        Assert.Equal("2 errors, 1 warning", result.Summary);
    }

    [Fact]
    public void Validator_DoesNotModifyTheChain()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 5);
        Validate(chain);
        Assert.Equal(5, chain.GetTransitionProbability(0, 0));
    }

    [Fact]
    public void ThrowIfInvalid_ListsErrors()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 0.5);

        var ex = Assert.Throws<MarkovChainValidationException>(() => Validate(chain).ThrowIfInvalid());
        Assert.Contains("Row “Sunny”", ex.Message);
        Validate(ExampleChains.Weather()).ThrowIfInvalid(); // does not throw
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1e-9)]
    [InlineData(0.01)]
    [InlineData(double.NaN)]
    public void Constructor_RejectsUnreasonableTolerance(double tolerance)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new MarkovChainValidator(tolerance));
}
