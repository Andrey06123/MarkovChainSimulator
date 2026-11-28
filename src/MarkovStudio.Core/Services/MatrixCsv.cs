using System.Globalization;
using System.Text;
using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Services;

/// <summary>
/// Exports and imports transition matrices as CSV, the format spreadsheets read and write.
/// </summary>
/// <remarks>
/// <para>Exported layout (comma-separated, invariant decimals, RFC 4180 quoting):</para>
/// <code>
/// From \ To,Sunny,Cloudy,Rainy
/// Sunny,0.7,0.2,0.1
/// Cloudy,0.3,0.4,0.3
/// Rainy,0.2,0.5,0.3
/// </code>
/// <para>Import is tolerant of what spreadsheets produce:</para>
/// <list type="bullet">
///   <item><description>Delimiter detected automatically: tab, semicolon (European Excel) or comma.</description></item>
///   <item><description>Cells accept everything the editor accepts: 0.25, 0,25 (with ; or tab), 1/4, 25 %; empty = 0.</description></item>
///   <item><description>A file without labels (numbers only) is accepted; states are then named S1, S2, ….</description></item>
/// </list>
/// <para>Row labels must repeat the column labels in the same order, and the matrix must be square.
/// Any problem is reported with its line and column; nothing is guessed or altered.</para>
/// </remarks>
public static class MatrixCsv
{
    /// <summary>Text of the top-left header cell.</summary>
    public const string CornerLabel = "From \\ To";

    // ------------------------------------------------------------------ export

    /// <summary>Writes the transition matrix as CSV.</summary>
    public static string Export(MarkovChain chain, char delimiter = ',')
    {
        ArgumentNullException.ThrowIfNull(chain);
        var text = new StringBuilder();
        text.AppendLine(string.Join(delimiter, new[] { CornerLabel }.Concat(chain.States.Select(s => s.Name)).Select(c => Quote(c, delimiter))));
        for (int i = 0; i < chain.StateCount; i++)
        {
            var cells = new List<string> { Quote(chain.States[i].Name, delimiter) };
            cells.AddRange(chain.GetTransitionRow(i).Select(v => v.ToString("R", CultureInfo.InvariantCulture)));
            text.AppendLine(string.Join(delimiter, cells));
        }
        return text.ToString();
    }

    /// <summary>Writes the CSV export to a file (UTF-8 with BOM so Excel detects the encoding).</summary>
    public static void ExportToFile(MarkovChain chain, string path)
        => File.WriteAllText(path, Export(chain), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

    private static string Quote(string field, char delimiter)
    {
        bool needsQuotes = field.Contains(delimiter) || field.Contains('"') || field.Contains('\n') || field.Contains('\r')
                           || field != field.Trim();
        return needsQuotes ? "\"" + field.Replace("\"", "\"\"") + "\"" : field;
    }

    // ------------------------------------------------------------------ import

    /// <summary>Reads a CSV file into a new chain (π(0) uniform; the file holds only the matrix).</summary>
    /// <exception cref="MarkovChainFileException">The file cannot be read or is not a square labelled matrix.</exception>
    public static ChainImportResult ImportFromFile(string path)
    {
        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new MarkovChainFileException($"The file could not be read: {ex.Message}", ex);
        }
        return Import(text, Path.GetFileNameWithoutExtension(path));
    }

    /// <summary>Parses CSV text into a new chain.</summary>
    public static ChainImportResult Import(string text, string? chainName = null)
    {
        var (names, matrix, hasHeader) = ParseMatrix(text);
        var chain = MarkovChain.Create(string.IsNullOrWhiteSpace(chainName) ? "Imported matrix" : chainName, names, matrix);
        var notes = new List<string> { "CSV files contain only the transition matrix; the initial distribution was set to uniform." };
        if (!hasHeader) notes.Add("The file has no state names; the states were named S1, S2, ….");
        return new ChainImportResult(chain, MarkovChainValidator.Default.Validate(chain), notes);
    }

    /// <summary>
    /// Parses a square, optionally labelled numeric table (CSV, semicolon or tab separated) without
    /// interpreting the numbers. Used for probability matrices and for transition-count tables.
    /// </summary>
    /// <returns>State names (S1, S2, … when unlabelled), the values, and whether a header row was present.</returns>
    /// <exception cref="MarkovChainFileException">The table is empty, not square, mislabelled or contains non-numbers.</exception>
    public static (List<string> Names, double[,] Values, bool HasHeader) ParseMatrix(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var lines = SplitLines(text);
        if (lines.Count == 0)
            throw new MarkovChainFileException("The CSV file is empty.");

        char delimiter = DetectDelimiter(lines[0].Text);
        var rows = lines.Select(l => (l.Number, Cells: ParseLine(l.Text, delimiter, l.Number))).ToList();

        bool hasHeader = rows[0].Cells.Skip(1).Any(c => !ProbabilityText.TryParse(c, out _, out _))
                         || (rows[0].Cells.Count > 0 && rows[0].Cells[0].Trim().Length > 0 && !ProbabilityText.TryParse(rows[0].Cells[0], out _, out _));

        List<string> names;
        List<(int Line, List<string> Values)> dataRows;
        if (hasHeader)
        {
            names = rows[0].Cells.Skip(1).Select(c => c.Trim()).ToList();
            if (names.Count == 0)
                throw new MarkovChainFileException("The header row contains no state names.");

            dataRows = [];
            for (int r = 1; r < rows.Count; r++)
            {
                var (line, cells) = rows[r];
                int index = r - 1;
                if (index >= names.Count)
                    throw new MarkovChainFileException($"Line {line}: there are more rows than states ({names.Count}); the matrix must be square.");
                string label = cells[0].Trim();
                if (!MarkovChain.StateNameComparer.Equals(label, names[index]))
                    throw new MarkovChainFileException(
                        $"Line {line}: the row is labelled “{label}”, but row {index + 1} must be “{names[index]}” to match column {index + 1}.");
                dataRows.Add((line, cells.Skip(1).ToList()));
            }
        }
        else
        {
            int n = rows[0].Cells.Count;
            names = Enumerable.Range(1, n).Select(i => $"S{i}").ToList();
            dataRows = rows.Select(r => (r.Number, r.Cells)).ToList();
        }

        int size = names.Count;
        if (dataRows.Count != size)
            throw new MarkovChainFileException($"The matrix has {dataRows.Count} rows but {size} columns; it must be square.");

        var matrix = new double[size, size];
        for (int i = 0; i < size; i++)
        {
            var (line, values) = dataRows[i];
            // Spreadsheets sometimes add trailing empty cells; ignore those, but not missing or extra values.
            while (values.Count > size && values[^1].Trim().Length == 0) values.RemoveAt(values.Count - 1);
            if (values.Count != size)
                throw new MarkovChainFileException($"Line {line}: expected {size} values but found {values.Count}.");

            for (int j = 0; j < size; j++)
            {
                if (!ProbabilityText.TryParse(values[j], out double value, out string? error))
                    throw new MarkovChainFileException($"Line {line}, column {j + (hasHeader ? 2 : 1)}: {error}");
                matrix[i, j] = value;
            }
        }

        return (names, matrix, hasHeader);
    }

    private static List<(int Number, string Text)> SplitLines(string text)
    {
        var result = new List<(int, string)>();
        string[] raw = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
        for (int i = 0; i < raw.Length; i++)
        {
            string line = i == 0 ? raw[i].TrimStart('﻿') : raw[i]; // strip a UTF-8 BOM
            if (line.Trim().Length > 0) result.Add((i + 1, line));
        }
        return result;
    }

    private static char DetectDelimiter(string header)
    {
        if (header.Contains('\t')) return '\t';
        if (header.Contains(';')) return ';';
        return ',';
    }

    /// <summary>Splits one CSV line, honouring double-quoted fields with "" escapes.</summary>
    private static List<string> ParseLine(string line, char delimiter, int lineNumber)
    {
        var cells = new List<string>();
        var current = new StringBuilder();
        bool quoted = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else current.Append(c);
            }
            else if (c == '"' && current.ToString().Trim().Length == 0)
            {
                current.Clear();
                quoted = true;
            }
            else if (c == delimiter)
            {
                cells.Add(current.ToString());
                current.Clear();
            }
            else
            {
                current.Append(c);
            }
        }

        if (quoted)
            throw new MarkovChainFileException($"Line {lineNumber}: a quoted field is not closed.");
        cells.Add(current.ToString());
        return cells;
    }
}
