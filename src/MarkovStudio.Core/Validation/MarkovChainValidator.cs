using MarkovStudio.Data;
using MarkovStudio.Models;

namespace MarkovStudio.Validation;

/// <summary>
/// Checks that a <see cref="MarkovChain"/> is a well-formed discrete-time Markov chain.
/// </summary>
/// <remarks>
/// <para>Rules (errors unless stated otherwise):</para>
/// <list type="number">
///   <item><description>There is at least one state.</description></item>
///   <item><description>States, matrix and π(0) have consistent dimensions.</description></item>
///   <item><description>Every state name is non-empty and unique (case-insensitive, ignoring surrounding spaces);
///   surrounding spaces alone are a warning.</description></item>
///   <item><description>Every P[i, j] and π(0)[i] is a finite number in [0, 1]. Values outside by no more than the
///   tolerance are only a warning — they come from floating-point rounding, not from user mistakes.</description></item>
///   <item><description>Every row of P sums to 1 within the tolerance (P is row-stochastic).</description></item>
///   <item><description>π(0) sums to 1 within the tolerance.</description></item>
/// </list>
/// <para>
/// The validator never modifies the chain. It reports every finding (not just the first) so the
/// editor can highlight all problematic cells at once.
/// </para>
/// </remarks>
public sealed class MarkovChainValidator
{
    /// <summary>Default absolute tolerance for comparisons with 0, 1 and row sums.</summary>
    public const double DefaultTolerance = 1e-9;

    /// <summary>A shared validator using <see cref="DefaultTolerance"/>.</summary>
    public static readonly MarkovChainValidator Default = new();

    /// <summary>Creates a validator.</summary>
    /// <param name="tolerance">Absolute tolerance; must be in (0, 1e-3].</param>
    public MarkovChainValidator(double tolerance = DefaultTolerance)
    {
        if (!(tolerance > 0 && tolerance <= 1e-3))
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "Tolerance must be in (0, 0.001].");
        Tolerance = tolerance;
    }

    /// <summary>Absolute numerical tolerance used by all checks.</summary>
    public double Tolerance { get; }

    /// <summary>Validates <paramref name="chain"/> and returns all findings.</summary>
    public ValidationResult Validate(MarkovChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var issues = new List<ValidationIssue>();

        int n = chain.StateCount;
        if (n == 0)
        {
            issues.Add(new(ValidationSeverity.Error, ValidationCode.NoStates, ValidationTarget.Chain,
                "The chain has no states. Add at least one state."));
            return new ValidationResult(issues);
        }

        TransitionMatrix matrix = chain.GetTransitionMatrix();
        ProbabilityDistribution initial = chain.GetInitialDistribution();
        if (matrix.Size != n || initial.Count != n)
        {
            issues.Add(new(ValidationSeverity.Error, ValidationCode.DimensionMismatch, ValidationTarget.Chain,
                $"Inconsistent dimensions: {n} states, a {matrix.Size}×{matrix.Size} matrix and {initial.Count} initial probabilities."));
            return new ValidationResult(issues);
        }

        ValidateStateNames(chain.States, issues);
        ValidateTransitionMatrix(chain.States, matrix, issues);
        ValidateInitialDistribution(chain.States, initial, issues);

        return new ValidationResult(issues);
    }

    // ------------------------------------------------------------------ state names

    private static void ValidateStateNames(IReadOnlyList<State> states, List<ValidationIssue> issues)
    {
        for (int i = 0; i < states.Count; i++)
        {
            string name = states[i].Name;
            if (string.IsNullOrWhiteSpace(name))
            {
                issues.Add(new(ValidationSeverity.Error, ValidationCode.EmptyStateName, ValidationTarget.StateName,
                    $"State #{i + 1} has no name.", Row: i));
            }
            else if (name != name.Trim())
            {
                issues.Add(new(ValidationSeverity.Warning, ValidationCode.StateNameWhitespace, ValidationTarget.StateName,
                    $"State name “{name}” has leading or trailing spaces.", Row: i));
            }
        }

        // Duplicates are compared after trimming: "Sunny " and "sunny" would look identical to a reader.
        var duplicateGroups = states
            .Select((state, index) => (Key: state.Name.Trim(), Index: index))
            .Where(x => x.Key.Length > 0)
            .GroupBy(x => x.Key, MarkovChain.StateNameComparer)
            .Where(g => g.Count() > 1);

        foreach (var group in duplicateGroups)
        {
            string positions = string.Join(", ", group.Select(x => $"#{x.Index + 1}"));
            foreach (var (_, index) in group)
            {
                issues.Add(new(ValidationSeverity.Error, ValidationCode.DuplicateStateName, ValidationTarget.StateName,
                    $"The name “{group.Key}” is used by more than one state ({positions}). State names must be unique.", Row: index));
            }
        }
    }

    // ------------------------------------------------------------------ transition matrix

    private void ValidateTransitionMatrix(IReadOnlyList<State> states, TransitionMatrix matrix, List<ValidationIssue> issues)
    {
        for (int i = 0; i < matrix.Size; i++)
        {
            bool rowIsFinite = true;
            for (int j = 0; j < matrix.Size; j++)
            {
                string label = $"P({Plain(states, i)} → {Plain(states, j)})";
                rowIsFinite &= ValidateProbability(matrix[i, j], label, ValidationTarget.TransitionCell, i, j, issues);
            }

            // A sum including NaN/∞ is meaningless; the cell errors already explain the problem.
            if (rowIsFinite)
                ValidateRowSum(states, matrix, i, issues);
        }
    }

    private void ValidateRowSum(IReadOnlyList<State> states, TransitionMatrix matrix, int row, List<ValidationIssue> issues)
    {
        double sum = matrix.RowSum(row);
        double difference = sum - 1.0;
        if (Math.Abs(difference) <= Tolerance) return;

        string state = Label(states, row), plain = Plain(states, row);
        string message = Math.Abs(sum) <= Tolerance
            ? $"Row {state} has no outgoing probability (it sums to 0). Every state must go somewhere; " +
              $"set P({plain} → {plain}) = 1 to make it an absorbing state."
            : $"Row {state} sums to {ProbabilityText.FormatForMessage(sum)} instead of 1 " +
              (difference < 0
                  ? $"({ProbabilityText.FormatForMessage(-difference)} is missing)."
                  : $"(exceeds 1 by {ProbabilityText.FormatForMessage(difference)}).");

        issues.Add(new(ValidationSeverity.Error, ValidationCode.RowSumNotOne, ValidationTarget.TransitionRow, message, Row: row));
    }

    // ------------------------------------------------------------------ initial distribution

    private void ValidateInitialDistribution(IReadOnlyList<State> states, ProbabilityDistribution initial, List<ValidationIssue> issues)
    {
        bool allFinite = true;
        for (int i = 0; i < initial.Count; i++)
            allFinite &= ValidateProbability(initial[i], $"π₀({Plain(states, i)})", ValidationTarget.InitialProbability, i, null, issues);

        if (!allFinite) return;

        double sum = initial.Sum;
        if (Math.Abs(sum - 1.0) > Tolerance)
        {
            issues.Add(new(ValidationSeverity.Error, ValidationCode.InitialSumNotOne, ValidationTarget.InitialDistribution,
                $"The initial distribution sums to {ProbabilityText.FormatForMessage(sum)} instead of 1."));
        }
    }

    // ------------------------------------------------------------------ shared helpers

    /// <summary>Checks a single probability value; returns false when it is not a finite number.</summary>
    private bool ValidateProbability(double value, string label, ValidationTarget target, int row, int? column, List<ValidationIssue> issues)
    {
        if (!double.IsFinite(value))
        {
            issues.Add(new(ValidationSeverity.Error, ValidationCode.NotFiniteNumber, target,
                $"{label} is not a finite number.", row, column));
            return false;
        }

        if (value < -Tolerance || value > 1.0 + Tolerance)
        {
            issues.Add(new(ValidationSeverity.Error, ValidationCode.ProbabilityOutOfRange, target,
                $"{label} = {ProbabilityText.FormatForMessage(value)} is outside the range [0, 1].", row, column));
        }
        else if (value < 0 || value > 1.0)
        {
            issues.Add(new(ValidationSeverity.Warning, ValidationCode.ProbabilityNearlyInRange, target,
                $"{label} = {ProbabilityText.FormatForMessage(value)} is outside [0, 1] by a rounding-sized amount.", row, column));
        }
        return true;
    }

    /// <summary>Readable reference to a state for messages, robust against empty names.</summary>
    private static string Label(IReadOnlyList<State> states, int index)
    {
        string name = states[index].Name.Trim();
        return name.Length > 0 ? $"“{name}”" : $"#{index + 1}";
    }

    /// <summary>Unquoted reference used inside formulas such as P(Sunny → Cloudy).</summary>
    private static string Plain(IReadOnlyList<State> states, int index)
    {
        string name = states[index].Name.Trim();
        return name.Length > 0 ? name : $"#{index + 1}";
    }
}
