using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.UI.Editor;

/// <summary>
/// Holds text the user typed into a probability cell that could not be parsed as a number.
/// </summary>
/// <remarks>
/// <para>
/// Such text cannot be stored in the model (it holds doubles), but discarding it or replacing it
/// with the previous value would silently change the user's input. Instead the editor keeps the
/// raw text here, keeps showing it in the cell, and reports an error until it is fixed.
/// </para>
/// <para>
/// Entries are keyed by state <see cref="State.Id"/> rather than by index, so they stay attached
/// to the right cell when other states are inserted or removed.
/// </para>
/// </remarks>
internal sealed class PendingInput
{
    private readonly Dictionary<(Guid From, Guid To), string> _transitions = [];
    private readonly Dictionary<Guid, string> _initialProbabilities = [];

    /// <summary>True when no unparsed input is waiting.</summary>
    public bool IsEmpty => _transitions.Count == 0 && _initialProbabilities.Count == 0;

    public void SetTransition(Guid from, Guid to, string text) => _transitions[(from, to)] = text;

    public void ClearTransition(Guid from, Guid to) => _transitions.Remove((from, to));

    public bool TryGetTransition(Guid from, Guid to, out string text)
        => _transitions.TryGetValue((from, to), out text!);

    public void SetInitial(Guid state, string text) => _initialProbabilities[state] = text;

    public void ClearInitial(Guid state) => _initialProbabilities.Remove(state);

    public bool TryGetInitial(Guid state, out string text)
        => _initialProbabilities.TryGetValue(state, out text!);

    /// <summary>Forgets all pending input (e.g. after loading another chain).</summary>
    public void Clear()
    {
        _transitions.Clear();
        _initialProbabilities.Clear();
    }

    /// <summary>Drops entries whose states no longer exist in <paramref name="chain"/>.</summary>
    public void Prune(MarkovChain chain)
    {
        var ids = chain.States.Select(s => s.Id).ToHashSet();
        foreach (var key in _transitions.Keys.Where(k => !ids.Contains(k.From) || !ids.Contains(k.To)).ToList())
            _transitions.Remove(key);
        foreach (var key in _initialProbabilities.Keys.Where(k => !ids.Contains(k)).ToList())
            _initialProbabilities.Remove(key);
    }

    /// <summary>Creates one error per unparsed cell, located so the editor can highlight it.</summary>
    public IEnumerable<ValidationIssue> CreateIssues(MarkovChain chain)
    {
        for (int i = 0; i < chain.StateCount; i++)
        {
            var from = chain.States[i];
            for (int j = 0; j < chain.StateCount; j++)
            {
                if (TryGetTransition(from.Id, chain.States[j].Id, out string text))
                    yield return CreateIssue($"P({Theme.DisplayName(from, i)} → {Theme.DisplayName(chain.States[j], j)})",
                        text, ValidationTarget.TransitionCell, i, j);
            }

            if (TryGetInitial(from.Id, out string initialText))
                yield return CreateIssue($"π₀({Theme.DisplayName(from, i)})", initialText, ValidationTarget.InitialProbability, i, null);
        }
    }

    private static ValidationIssue CreateIssue(string label, string text, ValidationTarget target, int row, int? column)
    {
        ProbabilityText.TryParse(text, out _, out string? error);
        return new ValidationIssue(ValidationSeverity.Error, ValidationCode.InvalidNumberText, target,
            $"{label}: {error}", row, column);
    }
}
