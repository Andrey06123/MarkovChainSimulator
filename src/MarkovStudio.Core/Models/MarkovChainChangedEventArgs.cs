namespace MarkovStudio.Models;

/// <summary>Describes which parts of a <see cref="MarkovChain"/> changed.</summary>
[Flags]
public enum MarkovChainChangeKind
{
    /// <summary>Nothing changed.</summary>
    None = 0,

    /// <summary>Chain name or description changed.</summary>
    Metadata = 1 << 0,

    /// <summary>States were added, removed or reordered (matrix dimensions changed).</summary>
    Structure = 1 << 1,

    /// <summary>A state was renamed or its description changed.</summary>
    StateDetails = 1 << 2,

    /// <summary>One or more transition probabilities changed.</summary>
    Transitions = 1 << 3,

    /// <summary>The initial distribution π(0) changed.</summary>
    InitialDistribution = 1 << 4,

    /// <summary>Everything should be considered changed (e.g. after loading a file).</summary>
    All = Metadata | Structure | StateDetails | Transitions | InitialDistribution,
}

/// <summary>Event data for <see cref="MarkovChain.Changed"/>.</summary>
public sealed class MarkovChainChangedEventArgs(MarkovChainChangeKind kind) : EventArgs
{
    /// <summary>The combined set of changes (several flags when updates were batched).</summary>
    public MarkovChainChangeKind Kind { get; } = kind;

    /// <summary>Convenience check for a specific kind of change.</summary>
    public bool Has(MarkovChainChangeKind kind) => (Kind & kind) != 0;
}
