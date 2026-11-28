using MarkovStudio.Analysis;
using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Services;
using MarkovStudio.Simulation;
using MarkovStudio.Validation;

namespace MarkovStudio.Tests.Services;

public class MarkovChainSerializerTests
{
    private static void AssertSameChain(MarkovChain expected, MarkovChain actual)
    {
        Assert.Equal(expected.Name, actual.Name);
        Assert.Equal(expected.Description, actual.Description);
        Assert.Equal(expected.States.Select(s => (s.Name, s.Description)), actual.States.Select(s => (s.Name, s.Description)));
        Assert.Equal(expected.GetTransitionMatrix().ToArray(), actual.GetTransitionMatrix().ToArray());
        Assert.Equal(expected.GetInitialDistribution().ToArray(), actual.GetInitialDistribution().ToArray());
    }

    [Theory]
    [MemberData(nameof(Examples))]
    public void RoundTrip_PreservesEverythingExactly(string title)
    {
        var original = ExampleChains.All.Single(e => e.Title == title).Create();
        var result = MarkovChainSerializer.FromJson(MarkovChainSerializer.ToJson(original));

        AssertSameChain(original, result.Chain);
        Assert.True(result.Validation.IsValid);
        Assert.Empty(result.Notes);
    }

    public static IEnumerable<object[]> Examples() => ExampleChains.All.Select(e => new object[] { e.Title });

    [Fact]
    public void RoundTrip_KeepsInvalidValuesUnchanged()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 0.123456789012345);
        chain.SetTransitionProbability(1, 1, 1.5);
        chain.RenameState(2, "");

        var result = MarkovChainSerializer.FromJson(MarkovChainSerializer.ToJson(chain));
        AssertSameChain(chain, result.Chain);
        Assert.False(result.Validation.IsValid);
    }

    [Fact]
    public void ToJson_WritesDocumentedShape()
    {
        string json = MarkovChainSerializer.ToJson(ExampleChains.Weather());
        Assert.Contains("\"format\": \"markov-studio-chain\"", json);
        Assert.Contains("\"formatVersion\": 1", json);
        Assert.Contains("\"transitionMatrix\"", json);
        Assert.Contains("\"initialDistribution\"", json);
    }

    [Fact]
    public void ToJson_RefusesNonFiniteValues()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, double.NaN);
        Assert.Throws<MarkovChainFileException>(() => MarkovChainSerializer.ToJson(chain));
    }

    [Fact]
    public void FromJson_AcceptsSparseTransitionsWithCommentsAndTrailingCommas()
    {
        const string json = """
            {
              // hand-written file
              "name": "Coin",
              "states": [ { "name": "Heads" }, { "name": "Tails" }, ],
              "transitions": [
                { "from": "Heads", "to": "Heads", "probability": 0.5 },
                { "from": "heads", "to": "Tails", "probability": 0.5 },
                { "from": "Tails", "to": "Heads", "probability": 1 },
              ],
              "initialDistribution": [1, 0]
            }
            """;
        var result = MarkovChainSerializer.FromJson(json);
        Assert.True(result.Validation.IsValid);
        Assert.Equal(1.0, result.Chain.GetTransitionProbability(1, 0));
        Assert.Equal(0.0, result.Chain.GetTransitionProbability(1, 1));
    }

    [Fact]
    public void FromJson_MissingInitialDistribution_UsesUniformWithNote()
    {
        var result = MarkovChainSerializer.FromJson("""{ "states": [{"name":"A"},{"name":"B"}], "transitionMatrix": [[1,0],[0,1]] }""");
        Assert.Equal(new[] { 0.5, 0.5 }, result.Chain.GetInitialDistribution());
        Assert.Single(result.Notes);
    }

    [Theory]
    [InlineData("not json", "not a valid")]
    [InlineData("""{ "transitionMatrix": [[1]] }""", "no “states”")]
    [InlineData("""{ "states": [{"description":"x"}], "transitionMatrix": [[1]] }""", "no “name”")]
    [InlineData("""{ "states": [{"name":"A"}] }""", "neither")]
    [InlineData("""{ "states": [{"name":"A"},{"name":"B"}], "transitionMatrix": [[1,0]] }""", "1 rows but there are 2")]
    [InlineData("""{ "states": [{"name":"A"},{"name":"B"}], "transitionMatrix": [[1,0],[1]] }""", "Row 2")]
    [InlineData("""{ "states": [{"name":"A"}], "transitionMatrix": [[1]], "initialDistribution": [0.5, 0.5] }""", "2 values but there are 1")]
    [InlineData("""{ "states": [{"name":"A"}], "transitions": [{"from":"A","to":"B","probability":1}] }""", "no state with that name")]
    [InlineData("""{ "states": [{"name":"A"}], "transitions": [{"from":"A","to":"A","probability":0.5},{"from":"A","to":"A","probability":0.5}] }""", "more than once")]
    [InlineData("""{ "states": [{"name":"A"}], "transitions": [{"from":"A","to":"A"}] }""", "no “probability”")]
    [InlineData("""{ "states": [{"name":"A"}], "transitionMatrix": [[1]], "transitions": [] }""", "not both")]
    [InlineData("""{ "formatVersion": 99, "states": [], "transitionMatrix": [] }""", "newer")]
    [InlineData("""{ "format": "something-else", "states": [], "transitionMatrix": [] }""", "Unknown file format")]
    [InlineData("""{ "states": [{"name":"A"}], "transitionMatrix": [["x"]] }""", "not a valid")]
    public void FromJson_RejectsStructuralProblemsWithReadableMessages(string json, string expectedFragment)
    {
        var ex = Assert.Throws<MarkovChainFileException>(() => MarkovChainSerializer.FromJson(json));
        Assert.Contains(expectedFragment, ex.Message);
    }

    [Fact]
    public void FromJson_SemanticErrorsAreReportedNotRejected()
    {
        var result = MarkovChainSerializer.FromJson("""{ "states": [{"name":"A"},{"name":"A"}], "transitionMatrix": [[0.5,0.4],[0,1]], "initialDistribution":[1,0] }""");
        Assert.False(result.Validation.IsValid);
        Assert.Contains(result.Validation.Errors, e => e.Code == ValidationCode.DuplicateStateName);
        Assert.Contains(result.Validation.Errors, e => e.Code == ValidationCode.RowSumNotOne);
        Assert.Equal(0.4, result.Chain.GetTransitionProbability(0, 1)); // not "corrected"
    }

    [Fact]
    public void SaveAndLoad_File()
    {
        string path = Path.Combine(Path.GetTempPath(), $"markov-test-{Guid.NewGuid():N}.json");
        try
        {
            var chain = ExampleChains.MachineReliability();
            MarkovChainSerializer.Save(chain, path);
            Assert.False(File.Exists(path + ".tmp"));
            AssertSameChain(chain, MarkovChainSerializer.Load(path).Chain);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Fact]
    public void Load_MissingFile_GivesFriendlyError()
        => Assert.Contains("could not be read", Assert.Throws<MarkovChainFileException>(() =>
            MarkovChainSerializer.Load(Path.Combine(Path.GetTempPath(), "does-not-exist-" + Guid.NewGuid() + ".json"))).Message);
}

public class MatrixCsvTests
{
    [Fact]
    public void Export_WritesLabelledMatrix()
    {
        string csv = MatrixCsv.Export(ExampleChains.Weather());
        var lines = csv.TrimEnd().Split(Environment.NewLine);
        Assert.Equal("From \\ To,Sunny,Cloudy,Rainy", lines[0]);
        Assert.Equal("Sunny,0.7,0.2,0.1", lines[1]);
        Assert.Equal(4, lines.Length);
    }

    [Fact]
    public void RoundTrip_PreservesMatrixAndNames()
    {
        var chain = ExampleChains.BoardGame();
        chain.RenameState(0, "Start, \"home\"");   // needs quoting
        var result = MatrixCsv.Import(MatrixCsv.Export(chain));

        Assert.Equal(chain.States.Select(s => s.Name), result.Chain.States.Select(s => s.Name));
        Assert.Equal(chain.GetTransitionMatrix().ToArray(), result.Chain.GetTransitionMatrix().ToArray());
        Assert.True(result.Validation.IsValid);
        Assert.Contains(result.Notes, n => n.Contains("uniform"));
    }

    [Fact]
    public void Import_EuropeanExcelSemicolonsAndDecimalCommas()
    {
        const string csv = "﻿From \\ To;Sunny;Cloudy\r\nSunny;0,75;0,25\r\nCloudy;1/2;50%\r\n\r\n";
        var result = MatrixCsv.Import(csv);
        Assert.Equal(new[] { "Sunny", "Cloudy" }, result.Chain.States.Select(s => s.Name));
        Assert.Equal(new double[,] { { 0.75, 0.25 }, { 0.5, 0.5 } }, result.Chain.GetTransitionMatrix().ToArray());
    }

    [Fact]
    public void Import_TabSeparatedWithEmptyCellsAsZero()
    {
        var result = MatrixCsv.Import(" \tA\tB\nA\t1\t\nB\t\t1\n");
        Assert.Equal(new double[,] { { 1, 0 }, { 0, 1 } }, result.Chain.GetTransitionMatrix().ToArray());
    }

    [Fact]
    public void Import_NumbersOnly_NamesStatesAutomatically()
    {
        var result = MatrixCsv.Import("0.5,0.5\n0.1,0.9\n");
        Assert.Equal(new[] { "S1", "S2" }, result.Chain.States.Select(s => s.Name));
        Assert.Equal(2, result.Notes.Count);
    }

    [Fact]
    public void Import_InvalidProbabilitiesAreKeptAndReported()
    {
        var result = MatrixCsv.Import(",A,B\nA,0.5,0.6\nB,0,1\n");
        Assert.False(result.Validation.IsValid);
        Assert.Equal(0.6, result.Chain.GetTransitionProbability(0, 1));
    }

    [Theory]
    [InlineData("", "empty")]
    [InlineData(",A,B\nA,1,0\n", "1 rows but 2 columns")]
    [InlineData(",A,B\nA,1,0\nC,0,1\n", "labelled “C”")]
    [InlineData(",A,B\nA,1\nB,0,1\n", "Line 2: expected 2 values but found 1")]
    [InlineData(",A,B\nA,1,x\nB,0,1\n", "Line 2, column 3")]
    [InlineData(",A\nA,1\nB,1\n", "more rows than states")]
    [InlineData(",\"A,1\nA,1\n", "not closed")]
    public void Import_RejectsStructuralProblemsWithLocation(string csv, string expectedFragment)
    {
        var ex = Assert.Throws<MarkovChainFileException>(() => MatrixCsv.Import(csv));
        Assert.Contains(expectedFragment, ex.Message);
    }
}

public class ExampleChainsTests
{
    [Fact]
    public void AllExamples_AreValidAndIndependent()
    {
        Assert.Equal(5, ExampleChains.All.Count);
        foreach (var example in ExampleChains.All)
        {
            var a = example.Create();
            Assert.True(MarkovChainValidator.Default.Validate(a).IsValid, example.Title);
            var b = example.Create();
            Assert.NotSame(a, b);
            Assert.NotEqual(a.States[0].Id, b.States[0].Id);
        }
    }

    [Fact]
    public void CustomerAndWebsite_HaveOneAbsorbingStateAndEveryoneLeaves()
    {
        foreach (var chain in new[] { ExampleChains.CustomerBehaviour(), ExampleChains.WebsiteNavigation() })
        {
            var analyzer = new MarkovChainAnalyzer(chain);
            Assert.Single(analyzer.Classification.AbsorbingStates);
            var absorption = analyzer.Absorption;
            for (int i = 0; i < absorption.TransientStates.Count; i++)
                Assert.Equal(1.0, absorption.AbsorptionProbabilities[i, 0], 12);
        }
    }

    [Fact]
    public void MachineReliability_IsIrreducibleAndAperiodic()
    {
        var analyzer = new MarkovChainAnalyzer(ExampleChains.MachineReliability());
        Assert.True(analyzer.Classification.IsIrreducible);
        Assert.True(analyzer.Classification.RecurrentClassesAperiodic);
        Assert.True(analyzer.Stationary.Unique![0] > 0.5); // the machine works most of the time
    }

    [Fact]
    public void BoardGame_HasExpectedStructure()
    {
        var chain = ExampleChains.BoardGame();
        var names = chain.States.Select(s => s.Name).ToList();
        Assert.DoesNotContain("Square 3", names); // shortcut square is never occupied
        Assert.DoesNotContain("Square 7", names); // slide square is never occupied
        Assert.Equal("Finish", names[^1]);

        // From Start the die gives 1, 2 or 3 → Square 1, Square 2, or the shortcut to Square 6.
        int start = 0;
        Assert.Equal(1.0 / 3, chain.GetTransitionProbability(start, names.IndexOf("Square 1")), 15);
        Assert.Equal(1.0 / 3, chain.GetTransitionProbability(start, names.IndexOf("Square 6")), 15);
    }

    [Fact]
    public void BoardGame_ExpectedTurnsMatchMonteCarlo()
    {
        var chain = ExampleChains.BoardGame();
        var analyzer = new MarkovChainAnalyzer(chain);
        double expected = analyzer.Absorption.ExpectedStepsToAbsorption[0]; // from Start
        double sd = Math.Sqrt(analyzer.Absorption.VarianceOfSteps[0]);

        var simulation = RandomSimulation.FromChain(chain, seed: 11);
        int finish = chain.StateCount - 1, runs = 20_000;
        long total = 0;
        for (int r = 0; r < runs; r++)
        {
            int state = simulation.SampleInitialState(), turns = 0;
            while (state != finish) { state = simulation.SampleNextState(state); turns++; }
            total += turns;
        }
        double mean = total / (double)runs;

        // The sample mean must lie within 4 standard errors of the exact value t = N·1.
        Assert.InRange(mean, expected - 4 * sd / Math.Sqrt(runs), expected + 4 * sd / Math.Sqrt(runs));
    }
}
