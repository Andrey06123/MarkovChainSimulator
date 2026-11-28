using MarkovStudio.Validation;

namespace MarkovStudio.UI;

/// <summary>
/// Provides the authoritative validation state of the chain being edited.
/// </summary>
/// <remarks>
/// Implemented by the editor, whose validation also includes input that could not be parsed
/// (text such as "abc" never reaches the model). Simulation and analysis views use this instead
/// of validating the model themselves, so they refuse to run while any cell is invalid.
/// <see cref="ValidationChanged"/> is raised after every model change has been processed, so
/// listeners can also use it as "the chain has settled after an edit".
/// </remarks>
internal interface IChainValidationSource
{
    /// <summary>Latest validation result.</summary>
    ValidationResult Validation { get; }

    /// <summary>Raised whenever <see cref="Validation"/> has been recomputed.</summary>
    event EventHandler? ValidationChanged;
}
