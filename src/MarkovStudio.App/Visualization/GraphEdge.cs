namespace MarkovStudio.Visualization;

/// <summary>A directed, weighted edge: one positive entry P[from, to] of the transition matrix.</summary>
/// <param name="From">Source node (current state).</param>
/// <param name="To">Target node (next state).</param>
/// <param name="Probability">The transition probability, copied from the model at build time.</param>
/// <param name="HasReverse">
/// True when the opposite edge (To → From) also exists. Both are then drawn as curves bending to
/// opposite sides so that neither hides the other.
/// </param>
public sealed record GraphEdge(GraphNode From, GraphNode To, double Probability, bool HasReverse)
{
    /// <summary>True for P(i → i): drawn as a loop outside the node.</summary>
    public bool IsSelfLoop => ReferenceEquals(From, To);
}
