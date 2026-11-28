using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Services;

/// <summary>
/// A chain read from a file, together with its validation result and informational notes.
/// </summary>
/// <remarks>
/// Files with <b>structural</b> problems (malformed JSON/CSV, wrong dimensions, unknown state
/// references, non-numeric values) never produce a result; they throw
/// <see cref="MarkovChainFileException"/>. A structurally sound file can still describe an
/// <b>invalid</b> chain (e.g. a row summing to 0.9); <see cref="Validation"/> reports that so the caller
/// can decide whether to accept it. Values are never altered on import.
/// </remarks>
/// <param name="Chain">The chain exactly as described by the file.</param>
/// <param name="Validation">Result of validating <paramref name="Chain"/>.</param>
/// <param name="Notes">Non-error remarks, e.g. "no initial distribution in the file; uniform used".</param>
public sealed record ChainImportResult(MarkovChain Chain, ValidationResult Validation, IReadOnlyList<string> Notes);

/// <summary>Thrown when a file cannot be read as a Markov chain; the message is suitable for users.</summary>
public sealed class MarkovChainFileException : Exception
{
    /// <summary>Creates the exception with a user-facing <paramref name="message"/>.</summary>
    public MarkovChainFileException(string message, Exception? inner = null) : base(message, inner)
    {
    }
}
