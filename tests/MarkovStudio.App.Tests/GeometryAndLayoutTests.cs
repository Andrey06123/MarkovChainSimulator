using MarkovStudio.Visualization;

namespace MarkovStudio.App.Tests;

public class GraphLayoutTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(8)]
    [InlineData(30)]
    public void Circular_NeighboursNeverOverlap(int count)
    {
        var positions = GraphLayout.Circular(count);
        Assert.Equal(count, positions.Length);

        float minDistance = float.MaxValue;
        for (int i = 0; i < count; i++)
            for (int j = i + 1; j < count; j++)
                minDistance = Math.Min(minDistance, Distance(positions[i], positions[j]));

        Assert.True(minDistance >= 2 * GraphNode.Radius + 40, $"min distance {minDistance}");
    }

    [Fact]
    public void Circular_StartsAtTopAndIsCentred()
    {
        var positions = GraphLayout.Circular(4);
        Assert.True(positions[0].Y < 0 && Math.Abs(positions[0].X) < 1e-3);
        Assert.True(Math.Abs(positions.Average(p => p.X)) < 1e-3);
        Assert.True(Math.Abs(positions.Average(p => p.Y)) < 1e-3);
    }

    [Fact]
    public void Circular_HandlesZeroAndOne()
    {
        Assert.Empty(GraphLayout.Circular(0));
        Assert.Equal(PointF.Empty, Assert.Single(GraphLayout.Circular(1)));
    }

    private static float Distance(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}

public class EdgeGeometryTests
{
    private static GraphNode Node(float x, float y) => new(Guid.NewGuid(), 0, "n", "", 0, false, new PointF(x, y));

    [Fact]
    public void StraightEdge_StartsAndEndsOnNodeBorders()
    {
        var a = Node(0, 0);
        var b = Node(300, 0);
        var geometry = EdgeGeometry.Compute(new GraphEdge(a, b, 0.5, HasReverse: false), PointF.Empty)!.Value;

        Assert.Equal(GraphNode.Radius, geometry.Start.X, 3);
        Assert.Equal(300 - GraphNode.Radius, geometry.Tip.X, 3);
        Assert.Equal(1f, geometry.Direction.X, 3);
        Assert.True(geometry.End.X < geometry.Tip.X); // stroke stops inside the arrowhead
        Assert.Equal(0f, geometry.LabelAnchor.Y, 3);
    }

    [Fact]
    public void OppositeEdges_CurveToOppositeSides()
    {
        var a = Node(0, 0);
        var b = Node(300, 0);
        var forward = EdgeGeometry.Compute(new GraphEdge(a, b, 0.5, HasReverse: true), PointF.Empty)!.Value;
        var backward = EdgeGeometry.Compute(new GraphEdge(b, a, 0.5, HasReverse: true), PointF.Empty)!.Value;

        Assert.True(Math.Sign(forward.LabelAnchor.Y) == -Math.Sign(backward.LabelAnchor.Y));
        Assert.True(Math.Abs(forward.LabelAnchor.Y) > 5);
    }

    [Fact]
    public void SelfLoop_PointsAwayFromCentroid()
    {
        var node = Node(200, 0);
        var geometry = EdgeGeometry.Compute(new GraphEdge(node, node, 0.3, false), new PointF(0, 0))!.Value;
        Assert.True(geometry.LabelAnchor.X > 200 + GraphNode.Radius);
    }

    [Fact]
    public void OverlappingNodes_ProduceNoGeometry()
        => Assert.Null(EdgeGeometry.Compute(new GraphEdge(Node(0, 0), Node(10, 0), 0.5, false), PointF.Empty));

    [Fact]
    public void StrokeWidth_GrowsWithProbabilityAndIsClamped()
    {
        Assert.True(EdgeGeometry.StrokeWidth(0.9) > EdgeGeometry.StrokeWidth(0.1));
        Assert.Equal(EdgeGeometry.StrokeWidth(1), EdgeGeometry.StrokeWidth(7));
        Assert.Equal(EdgeGeometry.StrokeWidth(0), EdgeGeometry.StrokeWidth(double.NaN));
    }

    [Theory]
    [InlineData(0.2, "0.2")]
    [InlineData(1.0 / 3.0, "0.333")]
    [InlineData(0.0004, "<0.001")]
    [InlineData(1.0, "1")]
    public void FormatProbability(double p, string expected)
        => Assert.Equal(expected, GraphStyle.FormatProbability(p));
}
