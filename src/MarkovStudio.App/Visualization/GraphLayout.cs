namespace MarkovStudio.Visualization;

/// <summary>Automatic node placement algorithms (world coordinates, centred on the origin).</summary>
public static class GraphLayout
{
    /// <summary>Minimum free space between neighbouring nodes on the circle.</summary>
    private const float NodeGap = 80f;

    /// <summary>
    /// Places <paramref name="count"/> nodes evenly on a circle, starting at the top and going
    /// clockwise. The radius grows with the node count so neighbours never overlap:
    /// the circumference 2πr must hold n · (node diameter + gap).
    /// </summary>
    public static PointF[] Circular(int count)
    {
        if (count <= 0) return [];
        if (count == 1) return [PointF.Empty];

        float radius = CircleRadius(count);
        var positions = new PointF[count];
        for (int i = 0; i < count; i++)
        {
            double angle = -Math.PI / 2 + 2 * Math.PI * i / count;
            positions[i] = new PointF((float)(radius * Math.Cos(angle)), (float)(radius * Math.Sin(angle)));
        }
        return positions;
    }

    /// <summary>Radius used by <see cref="Circular"/> for <paramref name="count"/> nodes.</summary>
    public static float CircleRadius(int count)
        => Math.Max(150f, count * (2 * GraphNode.Radius + NodeGap) / (2 * MathF.PI));

    /// <summary>
    /// Finds a position for a new node that is as far as possible from all existing nodes, by
    /// sampling candidate points on two rings around the existing nodes' centroid.
    /// </summary>
    public static PointF FindFreeSpot(IReadOnlyCollection<PointF> occupied)
    {
        if (occupied.Count == 0) return PointF.Empty;

        var centroid = new PointF(occupied.Average(p => p.X), occupied.Average(p => p.Y));
        float ringRadius = Math.Max(CircleRadius(occupied.Count + 1),
            occupied.Max(p => Distance(p, centroid)));

        PointF best = centroid;
        float bestClearance = -1;
        foreach (float radius in new[] { ringRadius, ringRadius + 2 * GraphNode.Radius + NodeGap })
        {
            for (int k = 0; k < 36; k++)
            {
                double angle = -Math.PI / 2 + 2 * Math.PI * k / 36;
                var candidate = new PointF(centroid.X + radius * (float)Math.Cos(angle), centroid.Y + radius * (float)Math.Sin(angle));
                float clearance = occupied.Min(p => Distance(p, candidate));

                // Prefer the inner ring unless the outer one is clearly better.
                if (clearance > bestClearance + 1f)
                {
                    best = candidate;
                    bestClearance = clearance;
                }
            }
            if (bestClearance >= 2 * GraphNode.Radius + NodeGap) break;
        }
        return best;
    }

    private static float Distance(PointF a, PointF b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
}
