namespace MarkovStudio.Models;

/// <summary>
/// A read-only view of one non-zero entry P[from, to] of a transition matrix.
/// </summary>
/// <remarks>
/// Transitions are never stored independently: they are always produced on demand from the
/// chain's transition matrix by <see cref="MarkovChain.GetTransitions"/>. This guarantees that
/// consumers such as the graph renderer can never drift out of sync with the matrix.
/// </remarks>
/// <param name="From">The current state.</param>
/// <param name="To">The next state.</param>
/// <param name="FromIndex">Row index of <paramref name="From"/> in the transition matrix.</param>
/// <param name="ToIndex">Column index of <paramref name="To"/> in the transition matrix.</param>
/// <param name="Probability">P(X(t+1) = To | X(t) = From).</param>
public sealed record Transition(State From, State To, int FromIndex, int ToIndex, double Probability)
{
    /// <summary>True when the transition leads back to the same state (drawn as a self-loop).</summary>
    public bool IsSelfLoop => FromIndex == ToIndex;

    /// <inheritdoc />
    public override string ToString() => $"{From.Name} → {To.Name} ({Probability:0.####})";
}
