using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Visualization;

namespace MarkovStudio.App.Tests;

public class GraphBuilderTests
{
    [Fact]
    public void Build_CreatesOneNodePerStateAndOneEdgePerPositiveEntry()
    {
        var chain = ExampleChains.Weather();
        var graph = GraphBuilder.Build(chain);

        Assert.Equal(3, graph.Nodes.Count);
        Assert.Equal(9, graph.Edges.Count);
        Assert.True(graph.IsFreshLayout);
        Assert.Equal(new[] { "Sunny", "Cloudy", "Rainy" }, graph.Nodes.Select(n => n.Label));

        var sunnyToCloudy = graph.Edges.Single(e => e.From.Label == "Sunny" && e.To.Label == "Cloudy");
        Assert.Equal(0.2, sunnyToCloudy.Probability);
        Assert.True(sunnyToCloudy.HasReverse);
    }

    [Fact]
    public void Build_SkipsZeroEntries_AndMarksOneWayEdges()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { 0.5, 0.5 }, { 0, 1 } }, [1, 0]);
        var graph = GraphBuilder.Build(chain);

        Assert.Equal(3, graph.Edges.Count);
        Assert.False(graph.Edges.Single(e => e.From.Label == "A" && e.To.Label == "B").HasReverse);
        Assert.True(graph.Nodes[1].IsAbsorbing);
        Assert.False(graph.Nodes[0].IsAbsorbing);
    }

    [Fact]
    public void Build_AlwaysReflectsCurrentMatrix()
    {
        var chain = ExampleChains.Weather();
        var first = GraphBuilder.Build(chain);

        chain.SetTransitionProbability(0, 2, 0.0);
        chain.SetTransitionProbability(0, 0, 0.8);
        var second = GraphBuilder.Build(chain, first);

        Assert.Equal(8, second.Edges.Count);
        Assert.Equal(0.8, second.Edges.Single(e => e.IsSelfLoop && e.From.Label == "Sunny").Probability);
    }

    [Fact]
    public void Build_KeepsMovedPositionsByStateId()
    {
        var chain = ExampleChains.Weather();
        var first = GraphBuilder.Build(chain);
        first.Nodes[1].Position = new PointF(500, -300);

        chain.RenameState(1, "Overcast");
        chain.InsertState(0, "Foggy");
        var second = GraphBuilder.Build(chain, first);

        Assert.False(second.IsFreshLayout);
        Assert.Equal(new PointF(500, -300), second.FindNode(chain.States[2].Id)!.Position);
        Assert.Equal("Overcast", second.Nodes[2].Label);
    }

    [Fact]
    public void Build_PlacesNewStatesAwayFromExistingOnes()
    {
        var chain = ExampleChains.Weather();
        var first = GraphBuilder.Build(chain);
        chain.AddState("Snowy");
        var second = GraphBuilder.Build(chain, first);

        var snowy = second.Nodes[3].Position;
        float minDistance = second.Nodes.Take(3).Min(n => Distance(n.Position, snowy));
        Assert.True(minDistance > 2 * GraphNode.Radius + 40, $"New node is only {minDistance} units from another node.");
    }

    [Fact]
    public void Build_WithNewStateIds_IsFreshLayout()
    {
        var first = GraphBuilder.Build(ExampleChains.Weather());
        var second = GraphBuilder.Build(ExampleChains.Weather(), first); // new Guids
        Assert.True(second.IsFreshLayout);
    }

    [Fact]
    public void Build_UsesPlaceholderForEmptyNames()
    {
        var chain = ExampleChains.Weather();
        chain.RenameState(2, "  ");
        Assert.Equal("#3", GraphBuilder.Build(chain).Nodes[2].Label);
    }

    [Fact]
    public void Build_EmptyChain_GivesEmptyGraph()
    {
        var graph = GraphBuilder.Build(new MarkovChain());
        Assert.Empty(graph.Nodes);
        Assert.Empty(graph.Edges);
    }

    [Fact]
    public void Build_IgnoresNonFiniteAndNegativeEntries()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { double.NaN, -0.5 }, { 0, 1 } }, [1, 0]);
        Assert.Single(GraphBuilder.Build(chain).Edges);
    }

    private static float Distance(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
