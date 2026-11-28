using MarkovStudio.Estimation;
using MarkovStudio.Examples;
using MarkovStudio.Services;
using MarkovStudio.Simulation;
using MarkovStudio.Validation;

namespace MarkovStudio.Tests.Estimation;

public class SequenceParserTests
{
    [Fact]
    public void Parse_DetectsSeparatorPerLineAndKeepsSpacesInNames()
    {
        const string text = """
            # comment
            Sunny → Cloudy -> Rainy
            Product page, Cart ,Checkout

            A B  B A
            X;Y
            P	Q
            """;
        var sequences = SequenceParser.Parse(text);

        Assert.Equal(5, sequences.Count);
        Assert.Equal(new[] { "Sunny", "Cloudy", "Rainy" }, sequences[0]);
        Assert.Equal(new[] { "Product page", "Cart", "Checkout" }, sequences[1]);
        Assert.Equal(new[] { "A", "B", "B", "A" }, sequences[2]);
        Assert.Equal(new[] { "X", "Y" }, sequences[3]);
        Assert.Equal(new[] { "P", "Q" }, sequences[4]);
    }

    [Fact]
    public void Parse_EmptyTextGivesNoSequences() => Assert.Empty(SequenceParser.Parse("\n  \n# only a comment\n"));
}

public class TransitionMatrixEstimatorTests
{
    [Fact]
    public void FromSequences_ComputesRelativeFrequencies()
    {
        // A A B A B B: A→A 1, A→B 2, B→A 1, B→B 1
        var result = TransitionMatrixEstimator.FromSequences(SequenceParser.Parse("A A B A B B"));
        var chain = result.Chain;

        Assert.Equal(new[] { "A", "B" }, chain.States.Select(s => s.Name));
        Assert.Equal(1.0 / 3, chain.GetTransitionProbability(0, 0), 15);
        Assert.Equal(2.0 / 3, chain.GetTransitionProbability(0, 1), 15);
        Assert.Equal(0.5, chain.GetTransitionProbability(1, 0), 15);
        Assert.Equal(new[] { 3.0, 2.0 }, result.RowTotals);
        Assert.Equal(5, result.TotalTransitions);
        Assert.Equal(new[] { 1.0, 0.0 }, chain.GetInitialDistribution()); // single sequence starts in A
        Assert.True(result.Validation.IsValid);
    }

    [Fact]
    public void FromSequences_CountsOnlyWithinSequencesAndUsesFirstStatesForInitial()
    {
        // The pair (B, C) across the line break must not be counted.
        var result = TransitionMatrixEstimator.FromSequences(SequenceParser.Parse("A → B\nC → A\nA → A"));
        var names = result.Chain.States.Select(s => s.Name).ToList();
        int a = names.IndexOf("A"), b = names.IndexOf("B"), c = names.IndexOf("C");

        Assert.Equal(0, result.Counts[b, c]);
        Assert.Equal(1, result.Counts[c, a]);
        Assert.Equal(2.0 / 3, result.Chain.GetInitialProbability(a), 15);
        Assert.Equal(1.0 / 3, result.Chain.GetInitialProbability(c), 15);
    }

    [Fact]
    public void FromSequences_MatchesStateNamesCaseInsensitively()
    {
        var result = TransitionMatrixEstimator.FromSequences(SequenceParser.Parse("Sunny sunny SUNNY"));
        Assert.Equal("Sunny", Assert.Single(result.Chain.States).Name);
        Assert.Equal(2, result.Counts[0, 0]);
    }

    [Theory]
    [InlineData(EmptyRowHandling.MakeAbsorbing, 1.0, 0.0, true)]
    [InlineData(EmptyRowHandling.Uniform, 0.5, 0.5, true)]
    [InlineData(EmptyRowHandling.LeaveEmpty, 0.0, 0.0, false)]
    public void StateWithoutOutgoingTransitions_FollowsChosenPolicy(EmptyRowHandling policy, double toExit, double toShop, bool valid)
    {
        // "Exit" ends every sequence, so nothing is observed leaving it.
        var result = TransitionMatrixEstimator.FromSequences(
            SequenceParser.Parse("Shop → Exit\nShop → Shop → Exit"), new EstimationOptions(policy));
        int exit = 1, shop = 0;

        Assert.Equal(new[] { exit }, result.EmptyRows);
        Assert.Equal(toExit, result.Chain.GetTransitionProbability(exit, exit), 15);
        Assert.Equal(toShop, result.Chain.GetTransitionProbability(exit, shop), 15);
        Assert.Equal(valid, result.Validation.IsValid);
        Assert.Contains(result.Notes, n => n.Contains("Exit"));
    }

    [Fact]
    public void Smoothing_AddsPseudoCounts()
    {
        var counts = new double[,] { { 3, 0 }, { 1, 1 } };
        var result = TransitionMatrixEstimator.FromCounts(["A", "B"], counts, new EstimationOptions(Smoothing: 1));

        Assert.Equal(4.0 / 5, result.Chain.GetTransitionProbability(0, 0), 15); // (3+1)/(3+2)
        Assert.Equal(1.0 / 5, result.Chain.GetTransitionProbability(0, 1), 15);
        Assert.Equal(0.5, result.Chain.GetTransitionProbability(1, 0), 15);
        Assert.Equal(0, result.Counts[0, 1]); // raw counts are kept unchanged
    }

    [Fact]
    public void FromCounts_InitialFromRowTotalsOrUniform()
    {
        var counts = new double[,] { { 6, 2 }, { 1, 1 } };
        var fromData = TransitionMatrixEstimator.FromCounts(["A", "B"], counts);
        Assert.Equal(new[] { 0.8, 0.2 }, fromData.Chain.GetInitialDistribution());

        var uniform = TransitionMatrixEstimator.FromCounts(["A", "B"], counts, new EstimationOptions(Initial: InitialDistributionSource.Uniform));
        Assert.Equal(new[] { 0.5, 0.5 }, uniform.Chain.GetInitialDistribution());
    }

    [Fact]
    public void FromCounts_AcceptsFractionalWeights()
    {
        var result = TransitionMatrixEstimator.FromCounts(["A", "B"], new double[,] { { 0.5, 1.5 }, { 2, 0 } });
        Assert.Equal(0.25, result.Chain.GetTransitionProbability(0, 0), 15);
        Assert.Equal(1.0, result.Chain.GetTransitionProbability(1, 0), 15);
    }

    [Theory]
    [InlineData(-1.0)]
    [InlineData(double.NaN)]
    public void FromCounts_RejectsNegativeOrNonNumericCounts(double bad)
        => Assert.Throws<MarkovChainFileException>(() =>
            TransitionMatrixEstimator.FromCounts(["A", "B"], new double[,] { { 1, bad }, { 1, 1 } }));

    [Fact]
    public void FromCounts_RejectsNegativeSmoothingAndEmptyData()
    {
        Assert.Throws<MarkovChainFileException>(() =>
            TransitionMatrixEstimator.FromCounts(["A"], new double[,] { { 1 } }, new EstimationOptions(Smoothing: -1)));
        Assert.Throws<MarkovChainFileException>(() => TransitionMatrixEstimator.FromSequences([]));
    }

    [Fact]
    public void CountTablePastedFromSpreadsheet_IsParsedAndNormalised()
    {
        var (names, counts, _) = MatrixCsv.ParseMatrix("From\\To;Sunny;Rainy\nSunny;30;10\nRainy;12;8\n");
        var result = TransitionMatrixEstimator.FromCounts(names, counts);
        Assert.Equal(0.75, result.Chain.GetTransitionProbability(0, 0), 15);
        Assert.Equal(0.6, result.Chain.GetTransitionProbability(1, 0), 15);
    }

    [Fact]
    public void LongSimulatedPath_RecoversTheTrueMatrix()
    {
        // Simulate the weather chain, then estimate it back from the observed path (consistency of the MLE).
        var weather = ExampleChains.Weather();
        var path = RandomSimulation.FromChain(weather, seed: 5).GeneratePath(200_000);
        var sequence = path.Select(i => weather.States[i].Name).ToList();

        var estimated = TransitionMatrixEstimator.FromSequences([sequence]).Chain;
        Assert.Equal(weather.States.Select(s => s.Name), estimated.States.Select(s => s.Name).OrderBy(n => weather.IndexOf(n)));
        for (int i = 0; i < 3; i++)
            for (int j = 0; j < 3; j++)
            {
                int ei = estimated.IndexOf(weather.States[i].Name), ej = estimated.IndexOf(weather.States[j].Name);
                Assert.Equal(weather.GetTransitionProbability(i, j), estimated.GetTransitionProbability(ei, ej), 2);
            }
    }

    [Fact]
    public void StandardError_ShrinksWithMoreObservations()
    {
        Assert.Equal(0.05, TransitionMatrixEstimator.StandardError(0.5, 100), 12);
        Assert.True(TransitionMatrixEstimator.StandardError(0.5, 10_000) < 0.006);
        Assert.True(double.IsNaN(TransitionMatrixEstimator.StandardError(0.5, 0)));
    }
}
