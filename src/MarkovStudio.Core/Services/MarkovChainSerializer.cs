using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Services;

/// <summary>
/// Saves and loads Markov chains as JSON.
/// </summary>
/// <remarks>
/// <para>File format (version 1):</para>
/// <code>
/// {
///   "format": "markov-studio-chain",
///   "formatVersion": 1,
///   "name": "Weather prediction",
///   "description": "…",
///   "states": [ { "name": "Sunny", "description": "…" }, … ],
///   "transitionMatrix": [ [0.7, 0.2, 0.1], … ],      // row = from, column = to
///   "initialDistribution": [1, 0, 0]
/// }
/// </code>
/// <para>
/// For hand-written files a sparse alternative to <c>transitionMatrix</c> is accepted:
/// <c>"transitions": [ { "from": "Sunny", "to": "Cloudy", "probability": 0.2 }, … ]</c>; omitted
/// pairs are 0 and every <c>from</c>/<c>to</c> must name an existing state. Saving always writes the
/// matrix form. Comments and trailing commas are tolerated when reading.
/// </para>
/// </remarks>
public static class MarkovChainSerializer
{
    /// <summary>Identifier written to every file.</summary>
    public const string FormatId = "markov-studio-chain";

    /// <summary>Current file format version.</summary>
    public const int CurrentVersion = 1;

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // ------------------------------------------------------------------ DTOs (the on-disk shape)

    private sealed class ChainFile
    {
        public string? Format { get; set; }
        public int? FormatVersion { get; set; }
        public string? Name { get; set; }
        public string? Description { get; set; }
        public List<StateEntry?>? States { get; set; }
        public double[]?[]? TransitionMatrix { get; set; }
        public List<TransitionEntry?>? Transitions { get; set; }
        public double[]? InitialDistribution { get; set; }
    }

    private sealed class StateEntry
    {
        public string? Name { get; set; }
        public string? Description { get; set; }
    }

    private sealed class TransitionEntry
    {
        public string? From { get; set; }
        public string? To { get; set; }
        public double? Probability { get; set; }
    }

    // ------------------------------------------------------------------ writing

    /// <summary>Serialises <paramref name="chain"/> to JSON (values written exactly, invalid ones included).</summary>
    public static string ToJson(MarkovChain chain)
    {
        ArgumentNullException.ThrowIfNull(chain);
        var matrix = chain.GetTransitionMatrix();
        var file = new ChainFile
        {
            Format = FormatId,
            FormatVersion = CurrentVersion,
            Name = chain.Name,
            Description = chain.Description,
            States = chain.States.Select(s => (StateEntry?)new StateEntry { Name = s.Name, Description = s.Description }).ToList(),
            TransitionMatrix = Enumerable.Range(0, chain.StateCount).Select(i => (double[]?)matrix.GetRow(i)).ToArray(),
            InitialDistribution = chain.GetInitialDistribution().ToArray(),
        };

        // JSON has no NaN/∞; such values can only exist mid-edit and are refused rather than corrupted.
        if (file.TransitionMatrix.Any(row => row!.Any(v => !double.IsFinite(v))) || file.InitialDistribution.Any(v => !double.IsFinite(v)))
            throw new MarkovChainFileException("The chain contains values that are not finite numbers (NaN or ∞) and cannot be saved. Fix them first.");

        return JsonSerializer.Serialize(file, Options);
    }

    /// <summary>Writes the chain to <paramref name="path"/> atomically (a crash never leaves a half-written file).</summary>
    public static void Save(MarkovChain chain, string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string json = ToJson(chain);
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(temporary, path, overwrite: true);
    }

    // ------------------------------------------------------------------ reading

    /// <summary>Reads a chain from a file.</summary>
    /// <exception cref="MarkovChainFileException">The file cannot be read or is structurally invalid.</exception>
    public static ChainImportResult Load(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string json;
        try
        {
            json = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new MarkovChainFileException($"The file could not be read: {ex.Message}", ex);
        }
        return FromJson(json);
    }

    /// <summary>Parses a chain from JSON text.</summary>
    /// <exception cref="MarkovChainFileException">The text is not a structurally valid chain file.</exception>
    public static ChainImportResult FromJson(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        ChainFile? file;
        try
        {
            file = JsonSerializer.Deserialize<ChainFile>(json, Options);
        }
        catch (JsonException ex)
        {
            string where = ex.LineNumber is long line ? $" (line {line + 1})" : string.Empty;
            throw new MarkovChainFileException($"The file is not a valid Markov Studio JSON file{where}: {FirstSentence(ex.Message)}", ex);
        }

        if (file is null)
            throw new MarkovChainFileException("The file is empty.");

        return Build(file);
    }

    private static ChainImportResult Build(ChainFile file)
    {
        var notes = new List<string>();

        if (file.Format is not null && file.Format != FormatId)
            throw new MarkovChainFileException($"Unknown file format “{file.Format}”; expected “{FormatId}”.");
        if (file.FormatVersion > CurrentVersion)
            throw new MarkovChainFileException(
                $"The file uses format version {file.FormatVersion}, which is newer than this version of Markov Studio supports ({CurrentVersion}).");

        // States
        if (file.States is null)
            throw new MarkovChainFileException("The file has no “states” list.");
        var names = new List<string>();
        var descriptions = new List<string?>();
        for (int i = 0; i < file.States.Count; i++)
        {
            var entry = file.States[i] ?? throw new MarkovChainFileException($"State #{i + 1} is null.");
            names.Add(entry.Name ?? throw new MarkovChainFileException($"State #{i + 1} has no “name”."));
            descriptions.Add(entry.Description);
        }
        int n = names.Count;

        // Transition probabilities: dense matrix or sparse list
        double[,] matrix = (file.TransitionMatrix, file.Transitions) switch
        {
            (not null, not null) => throw new MarkovChainFileException("Use either “transitionMatrix” or “transitions”, not both."),
            (not null, null) => ReadMatrix(file.TransitionMatrix, n),
            (null, not null) => ReadTransitionList(file.Transitions, names),
            _ when n == 0 => new double[0, 0],
            _ => throw new MarkovChainFileException("The file has neither a “transitionMatrix” nor a “transitions” list."),
        };

        // Initial distribution
        IReadOnlyList<double>? initial = null;
        if (file.InitialDistribution is not null)
        {
            if (file.InitialDistribution.Length != n)
                throw new MarkovChainFileException(
                    $"“initialDistribution” has {file.InitialDistribution.Length} values but there are {n} states.");
            initial = file.InitialDistribution;
        }
        else if (n > 0)
        {
            notes.Add("The file has no initial distribution; a uniform distribution was used.");
        }

        var chain = MarkovChain.Create(file.Name ?? MarkovChain.DefaultName, names, matrix, initial, file.Description);
        for (int i = 0; i < n; i++)
            chain.SetStateDescription(i, descriptions[i]);

        return new ChainImportResult(chain, MarkovChainValidator.Default.Validate(chain), notes);
    }

    private static double[,] ReadMatrix(double[]?[] rows, int n)
    {
        if (rows.Length != n)
            throw new MarkovChainFileException($"“transitionMatrix” has {rows.Length} rows but there are {n} states.");

        var matrix = new double[n, n];
        for (int i = 0; i < n; i++)
        {
            var row = rows[i] ?? throw new MarkovChainFileException($"Row {i + 1} of “transitionMatrix” is null.");
            if (row.Length != n)
                throw new MarkovChainFileException($"Row {i + 1} of “transitionMatrix” has {row.Length} values but there are {n} states.");
            for (int j = 0; j < n; j++) matrix[i, j] = row[j];
        }
        return matrix;
    }

    private static double[,] ReadTransitionList(List<TransitionEntry?> transitions, List<string> names)
    {
        int n = names.Count;
        var matrix = new double[n, n];
        var seen = new HashSet<(int, int)>();

        int Resolve(string? name, int entry, string field)
        {
            if (name is null)
                throw new MarkovChainFileException($"Transition #{entry} has no “{field}”.");
            var matches = Enumerable.Range(0, n).Where(i => MarkovChain.StateNameComparer.Equals(names[i].Trim(), name.Trim())).ToList();
            return matches.Count switch
            {
                1 => matches[0],
                0 => throw new MarkovChainFileException($"Transition #{entry} refers to “{name}” in “{field}”, but there is no state with that name."),
                _ => throw new MarkovChainFileException($"Transition #{entry} refers to “{name}”, but several states have that name."),
            };
        }

        for (int k = 0; k < transitions.Count; k++)
        {
            var t = transitions[k] ?? throw new MarkovChainFileException($"Transition #{k + 1} is null.");
            int from = Resolve(t.From, k + 1, "from");
            int to = Resolve(t.To, k + 1, "to");
            if (t.Probability is not double p)
                throw new MarkovChainFileException($"Transition #{k + 1} ({t.From} → {t.To}) has no “probability”.");
            if (!seen.Add((from, to)))
                throw new MarkovChainFileException($"The transition {t.From} → {t.To} is listed more than once.");
            matrix[from, to] = p;
        }
        return matrix;
    }

    private static string FirstSentence(string message)
    {
        int end = message.IndexOf(". ", StringComparison.Ordinal);
        return end > 0 ? message[..(end + 1)] : message;
    }
}
