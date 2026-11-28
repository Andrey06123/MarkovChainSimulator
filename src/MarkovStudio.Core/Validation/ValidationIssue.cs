namespace MarkovStudio.Validation;

/// <summary>How serious a validation finding is.</summary>
public enum ValidationSeverity
{
    /// <summary>The chain is not a valid Markov chain; simulation and analysis must not run.</summary>
    Error,

    /// <summary>The chain is usable but something looks suspicious (e.g. a name with stray spaces).</summary>
    Warning,
}

/// <summary>The part of the chain a finding refers to; lets the UI highlight the right cell.</summary>
public enum ValidationTarget
{
    /// <summary>The chain as a whole (e.g. "no states").</summary>
    Chain,

    /// <summary>The name of the state at <see cref="ValidationIssue.Row"/>.</summary>
    StateName,

    /// <summary>The matrix cell P[<see cref="ValidationIssue.Row"/>, <see cref="ValidationIssue.Column"/>].</summary>
    TransitionCell,

    /// <summary>Row <see cref="ValidationIssue.Row"/> of the matrix as a whole (its sum).</summary>
    TransitionRow,

    /// <summary>The initial probability π(0)[<see cref="ValidationIssue.Row"/>].</summary>
    InitialProbability,

    /// <summary>The initial distribution as a whole (its sum).</summary>
    InitialDistribution,
}

/// <summary>Machine-readable identifier of each kind of finding (stable for tests and filtering).</summary>
public enum ValidationCode
{
    /// <summary>The chain has no states.</summary>
    NoStates,
    /// <summary>Internal sizes of states, matrix and π(0) disagree (should only occur with corrupt input).</summary>
    DimensionMismatch,
    /// <summary>A state name is empty or whitespace.</summary>
    EmptyStateName,
    /// <summary>A state name has leading or trailing whitespace.</summary>
    StateNameWhitespace,
    /// <summary>Two or more states share a name (case-insensitively).</summary>
    DuplicateStateName,
    /// <summary>A value is NaN or infinite.</summary>
    NotFiniteNumber,
    /// <summary>Text typed into an input cell could not be parsed as a number (reported by the editor).</summary>
    InvalidNumberText,
    /// <summary>A value is clearly outside [0, 1].</summary>
    ProbabilityOutOfRange,
    /// <summary>A value is outside [0, 1] only by floating-point noise (within tolerance).</summary>
    ProbabilityNearlyInRange,
    /// <summary>A transition row does not sum to 1.</summary>
    RowSumNotOne,
    /// <summary>The initial distribution does not sum to 1.</summary>
    InitialSumNotOne,
}

/// <summary>A single validation finding with enough location information to highlight it in the UI.</summary>
/// <param name="Severity">Error or warning.</param>
/// <param name="Code">Kind of finding.</param>
/// <param name="Target">What the finding refers to.</param>
/// <param name="Message">A complete, user-facing sentence.</param>
/// <param name="Row">State/row index when applicable.</param>
/// <param name="Column">Column index for <see cref="ValidationTarget.TransitionCell"/>.</param>
public sealed record ValidationIssue(
    ValidationSeverity Severity,
    ValidationCode Code,
    ValidationTarget Target,
    string Message,
    int? Row = null,
    int? Column = null)
{
    /// <summary>True for <see cref="ValidationSeverity.Error"/>.</summary>
    public bool IsError => Severity == ValidationSeverity.Error;

    /// <inheritdoc />
    public override string ToString() => $"{Severity}: {Message}";
}
