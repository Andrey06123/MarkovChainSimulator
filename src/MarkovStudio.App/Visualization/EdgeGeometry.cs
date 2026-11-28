namespace MarkovStudio.Visualization;

/// <summary>
/// Pure geometry of one drawn edge, in world coordinates: a cubic Bézier from the source node's
/// border to the base of the arrowhead, the arrowhead tip and direction, and the label anchor.
/// </summary>
/// <remarks>
/// Separating geometry from painting keeps the renderer simple and lets the maths be unit-tested.
/// <list type="bullet">
///   <item><description>Straight edge: control point on the midpoint.</description></item>
///   <item><description>Edge with a reverse edge: quadratic curve bent along the normal; the two
///   directions bend to opposite sides because their normals point opposite ways.</description></item>
///   <item><description>Self-loop: a teardrop-shaped cubic outside the node, pointing away from
///   the graph centroid so it does not overlap other edges.</description></item>
/// </list>
/// </remarks>
public readonly record struct EdgeGeometry(
    PointF Start,
    PointF Control1,
    PointF Control2,
    PointF End,
    PointF Tip,
    PointF Direction,
    PointF LabelAnchor)
{
    /// <summary>Stroke width in world units for a probability (clamped to [0, 1]).</summary>
    public static float StrokeWidth(double probability)
        => 1.2f + 4.8f * (float)Math.Clamp(double.IsFinite(probability) ? probability : 0, 0, 1);

    /// <summary>Length of the arrowhead for a given stroke width.</summary>
    public static float ArrowLength(float strokeWidth) => 11f + 1.8f * strokeWidth;

    /// <summary>Half the width of the arrowhead base for a given stroke width.</summary>
    public static float ArrowHalfWidth(float strokeWidth) => 4.5f + 1.2f * strokeWidth;

    /// <summary>Computes the geometry of <paramref name="edge"/>; null when the nodes overlap exactly.</summary>
    public static EdgeGeometry? Compute(GraphEdge edge, PointF graphCentroid)
    {
        float width = StrokeWidth(edge.Probability);
        return edge.IsSelfLoop
            ? ComputeSelfLoop(edge.From.Position, graphCentroid)
            : ComputeBetween(edge.From.Position, edge.To.Position, edge.HasReverse, width);
    }

    private static EdgeGeometry? ComputeBetween(PointF a, PointF b, bool curved, float strokeWidth)
    {
        var delta = Subtract(b, a);
        float length = Length(delta);
        if (length < 2 * GraphNode.Radius + 2f) return null; // nodes overlap: nothing sensible to draw

        var normal = new PointF(-delta.Y / length, delta.X / length);
        float bend = curved ? Math.Clamp(length * 0.18f, 18f, 70f) : 0f;
        var control = Add(Midpoint(a, b), Scale(normal, bend));

        var start = Add(a, Scale(Normalize(Subtract(control, a)), GraphNode.Radius));
        var tip = Add(b, Scale(Normalize(Subtract(control, b)), GraphNode.Radius));
        var direction = Normalize(Subtract(tip, control));

        // Stop the stroke inside the arrowhead so its flat end is hidden.
        var end = Subtract(tip, Scale(direction, ArrowLength(strokeWidth) * 0.8f));

        // Quadratic (start, control, end) expressed as a cubic for Graphics.DrawBezier.
        var c1 = Add(start, Scale(Subtract(control, start), 2f / 3f));
        var c2 = Add(end, Scale(Subtract(control, end), 2f / 3f));

        // Point of the quadratic at t = 0.5.
        var label = new PointF(0.25f * start.X + 0.5f * control.X + 0.25f * tip.X,
                               0.25f * start.Y + 0.5f * control.Y + 0.25f * tip.Y);

        return new EdgeGeometry(start, c1, c2, end, tip, direction, label);
    }

    private static EdgeGeometry ComputeSelfLoop(PointF center, PointF graphCentroid)
    {
        var outward = Subtract(center, graphCentroid);
        outward = Length(outward) < 1f ? new PointF(0, -1) : Normalize(outward);
        float angle = MathF.Atan2(outward.Y, outward.X);

        const float spread = 0.42f;     // half-angle between loop ends on the node border (radians)
        const float controlSpread = 0.68f;
        const float reach = 3.3f;       // how far the control points extend, in node radii

        var start = Add(center, Scale(FromAngle(angle - spread), GraphNode.Radius));
        var tip = Add(center, Scale(FromAngle(angle + spread), GraphNode.Radius));
        var c1 = Add(center, Scale(FromAngle(angle - controlSpread), GraphNode.Radius * reach));
        var c2 = Add(center, Scale(FromAngle(angle + controlSpread), GraphNode.Radius * reach));
        var direction = Normalize(Subtract(tip, c2));

        // Cubic Bézier at t = 0.5 is (P0 + 3·C1 + 3·C2 + P3) / 8; push the label slightly outwards.
        var middle = new PointF((start.X + 3 * c1.X + 3 * c2.X + tip.X) / 8f, (start.Y + 3 * c1.Y + 3 * c2.Y + tip.Y) / 8f);
        var label = Add(middle, Scale(outward, 12f));

        return new EdgeGeometry(start, c1, c2, tip, tip, direction, label);
    }

    /// <summary>Point on the drawn Bézier at parameter <paramref name="t"/> ∈ [0, 1].</summary>
    public PointF PointAt(float t)
    {
        float u = 1 - t;
        float a = u * u * u, b = 3 * u * u * t, c = 3 * u * t * t, d = t * t * t;
        return new PointF(a * Start.X + b * Control1.X + c * Control2.X + d * End.X,
                          a * Start.Y + b * Control1.Y + c * Control2.Y + d * End.Y);
    }

    /// <summary>
    /// Candidate label positions in order of preference: the natural anchor first, then points
    /// further along the curve. The renderer picks the first one that does not collide.
    /// </summary>
    public IEnumerable<PointF> LabelCandidates()
    {
        yield return LabelAnchor;
        foreach (float t in new[] { 0.36f, 0.64f, 0.26f, 0.74f })
            yield return PointAt(t);
    }

    /// <summary>The three corners of the arrowhead triangle.</summary>
    public PointF[] ArrowHead(float strokeWidth)
    {
        float length = ArrowLength(strokeWidth), halfWidth = ArrowHalfWidth(strokeWidth);
        var baseCenter = Subtract(Tip, Scale(Direction, length));
        var perpendicular = new PointF(-Direction.Y, Direction.X);
        return [Tip, Add(baseCenter, Scale(perpendicular, halfWidth)), Subtract(baseCenter, Scale(perpendicular, halfWidth))];
    }

    // ---- small vector helpers ------------------------------------------------------------
    internal static PointF Add(PointF a, PointF b) => new(a.X + b.X, a.Y + b.Y);
    internal static PointF Subtract(PointF a, PointF b) => new(a.X - b.X, a.Y - b.Y);
    internal static PointF Scale(PointF a, float factor) => new(a.X * factor, a.Y * factor);
    internal static PointF Midpoint(PointF a, PointF b) => new((a.X + b.X) / 2f, (a.Y + b.Y) / 2f);
    internal static float Length(PointF a) => MathF.Sqrt(a.X * a.X + a.Y * a.Y);
    internal static PointF FromAngle(float radians) => new(MathF.Cos(radians), MathF.Sin(radians));

    internal static PointF Normalize(PointF a)
    {
        float length = Length(a);
        return length < 1e-6f ? new PointF(1, 0) : new PointF(a.X / length, a.Y / length);
    }
}
