namespace MarkovStudio.Visualization;

/// <summary>
/// Immutable-structure graph representation of a Markov chain (nodes + edges) that the renderer
/// draws. Created by <see cref="GraphBuilder"/>; only node positions change afterwards.
/// </summary>
public sealed class MarkovGraph
{
    /// <summary>A graph with no nodes.</summary>
    public static readonly MarkovGraph Empty = new([], [], isFreshLayout: true);

    public MarkovGraph(IReadOnlyList<GraphNode> nodes, IReadOnlyList<GraphEdge> edges, bool isFreshLayout)
    {
        Nodes = nodes;
        Edges = edges;
        IsFreshLayout = isFreshLayout;
    }

    /// <summary>Nodes in matrix order.</summary>
    public IReadOnlyList<GraphNode> Nodes { get; }

    /// <summary>All edges with positive probability.</summary>
    public IReadOnlyList<GraphEdge> Edges { get; }

    /// <summary>
    /// True when no node kept a previous position (first build, new chain loaded, layout reset);
    /// the view then zooms to fit.
    /// </summary>
    public bool IsFreshLayout { get; }

    /// <summary>Finds the node of a state, or null.</summary>
    public GraphNode? FindNode(Guid stateId) => Nodes.FirstOrDefault(n => n.StateId == stateId);

    /// <summary>Edges leaving <paramref name="node"/> (including its self-loop).</summary>
    public IEnumerable<GraphEdge> OutgoingEdges(GraphNode node) => Edges.Where(e => ReferenceEquals(e.From, node));

    /// <summary>Edges entering <paramref name="node"/> from other nodes.</summary>
    public IEnumerable<GraphEdge> IncomingEdges(GraphNode node) => Edges.Where(e => ReferenceEquals(e.To, node) && !e.IsSelfLoop);

    /// <summary>Topmost node containing <paramref name="worldPoint"/>, or null.</summary>
    public GraphNode? HitTest(PointF worldPoint)
    {
        for (int i = Nodes.Count - 1; i >= 0; i--)
            if (Nodes[i].Contains(worldPoint)) return Nodes[i];
        return null;
    }

    /// <summary>Average node position (used to point self-loops away from the graph).</summary>
    public PointF Centroid()
    {
        if (Nodes.Count == 0) return PointF.Empty;
        return new PointF(Nodes.Average(n => n.Position.X), Nodes.Average(n => n.Position.Y));
    }

    /// <summary>Bounding box of all node centres in world coordinates.</summary>
    public RectangleF NodeBounds()
    {
        if (Nodes.Count == 0) return RectangleF.Empty;
        float left = Nodes.Min(n => n.Position.X), top = Nodes.Min(n => n.Position.Y);
        float right = Nodes.Max(n => n.Position.X), bottom = Nodes.Max(n => n.Position.Y);
        return RectangleF.FromLTRB(left, top, right, bottom);
    }
}
