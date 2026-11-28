namespace MarkovStudio.Validation;

/// <summary>
/// The outcome of validating a chain: an ordered list of findings plus lookup helpers the
/// editor uses to decide which cells to highlight.
/// </summary>
public sealed class ValidationResult
{
    /// <summary>A result with no findings.</summary>
    public static readonly ValidationResult Empty = new([]);

    /// <summary>Creates a result from a list of findings.</summary>
    public ValidationResult(IReadOnlyList<ValidationIssue> issues)
        => Issues = issues ?? throw new ArgumentNullException(nameof(issues));

    /// <summary>
    /// Returns a new result containing <paramref name="additionalIssues"/> followed by this
    /// result's findings (e.g. editor input errors combined with model validation).
    /// </summary>
    public ValidationResult Combine(IEnumerable<ValidationIssue> additionalIssues)
    {
        ArgumentNullException.ThrowIfNull(additionalIssues);
        var combined = additionalIssues.Concat(Issues).ToList();
        return combined.Count == Issues.Count ? this : new ValidationResult(combined);
    }

    /// <summary>All findings, in the order they were detected.</summary>
    public IReadOnlyList<ValidationIssue> Issues { get; }

    /// <summary>True when there are no errors (warnings are allowed).</summary>
    public bool IsValid => !Issues.Any(i => i.IsError);

    /// <summary>Only the errors.</summary>
    public IEnumerable<ValidationIssue> Errors => Issues.Where(i => i.IsError);

    /// <summary>Only the warnings.</summary>
    public IEnumerable<ValidationIssue> Warnings => Issues.Where(i => !i.IsError);

    /// <summary>Findings for the transition cell P[row, column].</summary>
    public IEnumerable<ValidationIssue> ForTransitionCell(int row, int column)
        => Issues.Where(i => i.Target == ValidationTarget.TransitionCell && i.Row == row && i.Column == column);

    /// <summary>Findings about the sum of matrix row <paramref name="row"/>.</summary>
    public IEnumerable<ValidationIssue> ForTransitionRow(int row)
        => Issues.Where(i => i.Target == ValidationTarget.TransitionRow && i.Row == row);

    /// <summary>Findings about the name of state <paramref name="index"/>.</summary>
    public IEnumerable<ValidationIssue> ForStateName(int index)
        => Issues.Where(i => i.Target == ValidationTarget.StateName && i.Row == index);

    /// <summary>Findings about π(0)[<paramref name="index"/>].</summary>
    public IEnumerable<ValidationIssue> ForInitialProbability(int index)
        => Issues.Where(i => i.Target == ValidationTarget.InitialProbability && i.Row == index);

    /// <summary>Findings about the initial distribution as a whole.</summary>
    public IEnumerable<ValidationIssue> ForInitialDistribution()
        => Issues.Where(i => i.Target == ValidationTarget.InitialDistribution);

    /// <summary>Short status text such as "Valid", "Valid (1 warning)" or "2 errors, 1 warning".</summary>
    public string Summary
    {
        get
        {
            int errors = Errors.Count(), warnings = Warnings.Count();
            string warningText = warnings == 1 ? "1 warning" : $"{warnings} warnings";
            if (errors == 0)
                return warnings == 0 ? "Valid" : $"Valid ({warningText})";
            string errorText = errors == 1 ? "1 error" : $"{errors} errors";
            return warnings == 0 ? errorText : $"{errorText}, {warningText}";
        }
    }

    /// <summary>
    /// Throws <see cref="MarkovChainValidationException"/> if there are errors. Simulation and
    /// analysis engines call this so they never compute on an invalid chain.
    /// </summary>
    public void ThrowIfInvalid()
    {
        if (!IsValid) throw new MarkovChainValidationException(this);
    }
}

/// <summary>Thrown when an operation requires a valid chain but validation found errors.</summary>
public sealed class MarkovChainValidationException(ValidationResult result)
    : InvalidOperationException(BuildMessage(result))
{
    /// <summary>The validation result that caused the exception.</summary>
    public ValidationResult Result { get; } = result;

    private static string BuildMessage(ValidationResult result)
    {
        var errors = result.Errors.Take(5).Select(e => "• " + e.Message).ToList();
        int remaining = result.Errors.Count() - errors.Count;
        if (remaining > 0) errors.Add($"• …and {remaining} more.");
        return "The Markov chain is not valid:" + Environment.NewLine + string.Join(Environment.NewLine, errors);
    }
}
