namespace MarkovStudio.Visualization;

/// <summary>
/// A state as it appears in the graph: a snapshot of the state's display data plus a position.
/// </summary>
/// <remarks>
/// Display data (label, π₀, absorbing flag) is copied from the model when the graph is built and
/// never edited here. <see cref="Position"/> is pure view state: it lives in "world" coordinates
/// (independent of zoom and pan) and is carried over between rebuilds by <see cref="StateId"/>.
/// </remarks>
public sealed class GraphNode
{
    /// <summary>Radius of a node circle in world units.</summary>
    public const float Radius = 34f;

    public GraphNode(Guid stateId, int index, string label, string description, double initialProbability, bool isAbsorbing, PointF position)
    {
        StateId = stateId;
        Index = index;
        Label = label;
        Description = description;
        InitialProbability = initialProbability;
        IsAbsorbing = isAbsorbing;
        Position = position;
    }

    /// <summary>Identifier of the underlying <see cref="Models.State"/>.</summary>
    public Guid StateId { get; }

    /// <summary>Row/column index of the state in the transition matrix.</summary>
    public int Index { get; }

    /// <summary>Text drawn inside the node.</summary>
    public string Label { get; }

    /// <summary>State description, shown in tooltips.</summary>
    public string Description { get; }

    /// <summary>π₀ of the state; non-zero values are shown under the label.</summary>
    public double InitialProbability { get; }

    /// <summary>True when P(i → i) = 1; drawn with a double border (standard notation).</summary>
    public bool IsAbsorbing { get; }

    /// <summary>Centre of the node in world coordinates. Changed by layout and by dragging.</summary>
    public PointF Position { get; set; }

    /// <summary>True when <paramref name="worldPoint"/> lies inside the node circle.</summary>
    public bool Contains(PointF worldPoint)
    {
        float dx = worldPoint.X - Position.X, dy = worldPoint.Y - Position.Y;
        return dx * dx + dy * dy <= Radius * Radius;
    }

    public override string ToString() => Label;
}
