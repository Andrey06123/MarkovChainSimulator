namespace MarkovStudio.Models;

/// <summary>
/// A single state (a possible situation of the modelled system) of a Markov chain.
/// </summary>
/// <remarks>
/// <para>
/// A state is identified by a stable <see cref="Id"/> that survives renaming, so that
/// UI elements such as graph node positions can be kept across edits.
/// </para>
/// <para>
/// The name can only be changed through <see cref="MarkovChain.RenameState"/>; this keeps
/// change notification in one place. The model does not reject empty or duplicate names:
/// while the user is editing, such values are allowed to exist and are reported by the
/// validator instead of being silently corrected.
/// </para>
/// </remarks>
public sealed class State
{
    /// <summary>Creates a state with a newly generated identifier.</summary>
    public State(string name, string? description = null)
        : this(Guid.NewGuid(), name, description)
    {
    }

    /// <summary>Creates a state with an explicit identifier (used when cloning or loading).</summary>
    public State(Guid id, string name, string? description = null)
    {
        Id = id;
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Description = description ?? string.Empty;
    }

    /// <summary>Stable identifier of the state, independent of its name and position.</summary>
    public Guid Id { get; }

    /// <summary>Display name, e.g. "Sunny". Must be unique and non-empty for a valid chain.</summary>
    public string Name { get; internal set; }

    /// <summary>Optional free-text explanation of what the state represents.</summary>
    public string Description { get; internal set; }

    /// <summary>Returns a deep copy that keeps the same <see cref="Id"/>.</summary>
    internal State Clone() => new(Id, Name, Description);

    /// <inheritdoc />
    public override string ToString() => Name;
}
