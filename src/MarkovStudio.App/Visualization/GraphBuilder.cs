using MarkovStudio.Models;

namespace MarkovStudio.Visualization;

/// <summary>
/// Converts the current <see cref="MarkovChain"/> into a <see cref="MarkovGraph"/>.
/// </summary>
/// <remarks>
/// The graph is always regenerated from the model: edges come from
/// <see cref="MarkovChain.GetTransitions"/>, so probabilities shown in the graph can never drift
/// from the matrix. Only node positions are carried over from the previous graph (matched by
/// state id) so that the user's manual arrangement survives edits.
/// </remarks>
public static class GraphBuilder
{
    /// <summary>Tolerance for detecting absorbing states (P(i → i) = 1).</summary>
    private const double AbsorbingTolerance = 1e-9;

    /// <summary>Builds a graph for <paramref name="chain"/>.</summary>
    /// <param name="chain">The model to visualise.</param>
    /// <param name="previous">The previously displayed graph whose positions should be kept, or null for a fresh layout.</param>
    public static MarkovGraph Build(MarkovChain chain, MarkovGraph? previous = null)
    {
        ArgumentNullException.ThrowIfNull(chain);
        int n = chain.StateCount;

        // 1. Positions: reuse known ones, remember which states are new.
        var knownPositions = previous?.Nodes.ToDictionary(node => node.StateId, node => node.Position) ?? [];
        var positions = new PointF?[n];
        for (int i = 0; i < n; i++)
            if (knownPositions.TryGetValue(chain.States[i].Id, out var position))
                positions[i] = position;

        bool isFresh = positions.All(p => p is null);
        if (isFresh)
        {
            var circle = GraphLayout.Circular(n);
            for (int i = 0; i < n; i++) positions[i] = circle[i];
        }
        else
        {
            // Place each new state in the emptiest area around the existing arrangement.
            var occupied = positions.Where(p => p is not null).Select(p => p!.Value).ToList();
            for (int i = 0; i < n; i++)
            {
                if (positions[i] is not null) continue;
                var spot = GraphLayout.FindFreeSpot(occupied);
                positions[i] = spot;
                occupied.Add(spot);
            }
        }

        // 2. Nodes: a snapshot of each state's display data.
        var nodes = new GraphNode[n];
        for (int i = 0; i < n; i++)
        {
            var state = chain.States[i];
            string label = string.IsNullOrWhiteSpace(state.Name) ? $"#{i + 1}" : state.Name.Trim();
            bool absorbing = Math.Abs(chain.GetTransitionProbability(i, i) - 1.0) <= AbsorbingTolerance;
            nodes[i] = new GraphNode(state.Id, i, label, state.Description, chain.GetInitialProbability(i), absorbing, positions[i]!.Value);
        }

        // 3. Edges: one per positive matrix entry.
        var transitions = chain.GetTransitions();
        var existing = transitions.Select(t => (t.FromIndex, t.ToIndex)).ToHashSet();
        var edges = transitions
            .Select(t => new GraphEdge(nodes[t.FromIndex], nodes[t.ToIndex], t.Probability,
                HasReverse: t.FromIndex != t.ToIndex && existing.Contains((t.ToIndex, t.FromIndex))))
            .ToList();

        return new MarkovGraph(nodes, edges, isFresh);
    }
}
