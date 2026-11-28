using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.UI.Editor;

/// <summary>
/// Spreadsheet-like editor for the transition matrix P. Row i = current state, column j = next
/// state; a final read-only "Σ" column shows each row sum.
/// </summary>
/// <remarks>
/// <para>
/// The grid holds no probabilities of its own: it displays values read from the
/// <see cref="MarkovChain"/> (or raw text from <see cref="PendingInput"/> for cells that could
/// not be parsed) and writes every committed edit straight back to the model.
/// </para>
/// <para>Keyboard: type to edit, F2 to edit in place, Del sets selected cells to 0,
/// Ctrl+V pastes a tab-separated block (e.g. copied from Excel), Ctrl+C copies.</para>
/// </remarks>
internal sealed class TransitionMatrixGrid : DataGridView
{
    private MarkovChain? _chain;
    private PendingInput? _pending;

    /// <summary>True while the grid itself writes cell values, so those writes are not treated as user edits.</summary>
    private bool _updating;

    public TransitionMatrixGrid()
    {
        DoubleBuffered = true;
        Theme.StyleGrid(this);
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.AutoSizeToAllHeaders;
        SelectionMode = DataGridViewSelectionMode.CellSelect;
        MultiSelect = true;
        TopLeftHeaderCell.Value = "From \\ To";
        TopLeftHeaderCell.Style.Font = Theme.UiFont;
        TopLeftHeaderCell.Style.ForeColor = Theme.MutedText;
        TopLeftHeaderCell.ToolTipText = "Rows: current state. Columns: next state.";
    }

    /// <summary>Raised after the user committed input (also when only pending text changed).</summary>
    public event EventHandler? InputCommitted;

    /// <summary>Index of the read-only row-sum column.</summary>
    private int SumColumnIndex => _chain?.StateCount ?? 0;

    /// <summary>Row of the current cell, i.e. the "from" state the user is working on, or -1.</summary>
    public int CurrentStateIndex => CurrentCell?.RowIndex ?? -1;

    /// <summary>Attaches the grid to a chain and its pending-input store.</summary>
    public void Bind(MarkovChain chain, PendingInput pending)
    {
        _chain = chain;
        _pending = pending;
        RebuildStructure();
    }

    // ------------------------------------------------------------------ rendering

    /// <summary>Recreates rows and columns to match the current number of states.</summary>
    public void RebuildStructure()
    {
        if (_chain is null) return;
        var previous = CurrentCell is { } cell ? (cell.RowIndex, cell.ColumnIndex) : (-1, -1);

        _updating = true;
        SuspendLayout();
        try
        {
            Rows.Clear();
            Columns.Clear();

            int n = _chain.StateCount;
            for (int j = 0; j < n; j++)
            {
                Columns.Add(new DataGridViewTextBoxColumn
                {
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    ValueType = typeof(string),
                    MinimumWidth = 72,
                    FillWeight = 100,
                    DefaultCellStyle = new DataGridViewCellStyle
                    {
                        Alignment = DataGridViewContentAlignment.MiddleRight,
                        Font = Theme.NumberFont,
                    },
                });
            }

            if (n > 0)
            {
                Columns.Add(new DataGridViewTextBoxColumn
                {
                    HeaderText = "Σ row",
                    ReadOnly = true,
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    MinimumWidth = 84,
                    FillWeight = 80,
                    DefaultCellStyle = new DataGridViewCellStyle
                    {
                        Alignment = DataGridViewContentAlignment.MiddleRight,
                        Font = Theme.NumberBoldFont,
                        BackColor = Theme.HeaderBack,
                        SelectionBackColor = Theme.HeaderBack,
                    },
                });
                Columns[n].HeaderCell.ToolTipText = "Sum of each row. Every row must sum to 1.";
                Rows.Add(n);
            }

            RefreshHeaders();
            RefreshValues();

            if (previous.Item1 >= 0 && previous.Item1 < RowCount && previous.Item2 >= 0 && previous.Item2 < ColumnCount)
                CurrentCell = this[previous.Item2, previous.Item1];
        }
        finally
        {
            ResumeLayout();
            _updating = false;
        }
    }

    /// <summary>Updates row and column headers from the state names.</summary>
    public void RefreshHeaders()
    {
        if (_chain is null || ColumnCount != _chain.StateCount + 1) return;
        for (int i = 0; i < _chain.StateCount; i++)
        {
            string name = Theme.DisplayName(_chain.States[i], i);
            Columns[i].HeaderText = name;
            Columns[i].HeaderCell.ToolTipText = $"Next state: {name}";
            Rows[i].HeaderCell.Value = name;
            Rows[i].HeaderCell.ToolTipText = $"Current state: {name}";
        }
    }

    /// <summary>Writes every probability (or its pending raw text) and every row sum into the cells.</summary>
    public void RefreshValues()
    {
        if (_chain is null || _pending is null || ColumnCount != _chain.StateCount + 1) return;

        bool wasUpdating = _updating;
        _updating = true;
        try
        {
            for (int i = 0; i < _chain.StateCount; i++)
            {
                bool rowComputable = true;
                for (int j = 0; j < _chain.StateCount; j++)
                {
                    var cell = this[j, i];
                    if (cell.IsInEditMode) continue;

                    if (_pending.TryGetTransition(_chain.States[i].Id, _chain.States[j].Id, out string raw))
                    {
                        cell.Value = raw;
                        rowComputable = false;
                    }
                    else
                    {
                        double p = _chain.GetTransitionProbability(i, j);
                        cell.Value = ProbabilityText.Format(p);
                        rowComputable &= double.IsFinite(p);
                    }
                }

                this[SumColumnIndex, i].Value = rowComputable
                    ? ProbabilityText.Format(Math.Round(NumericSum.Compensated(_chain.GetTransitionRow(i)), 10))
                    : "—";
            }
        }
        finally
        {
            _updating = wasUpdating;
        }
    }

    /// <summary>Colours cells, row sums and headers according to <paramref name="result"/> and sets tooltips.</summary>
    public void ApplyValidation(ValidationResult result)
    {
        if (_chain is null || ColumnCount != _chain.StateCount + 1) return;

        for (int i = 0; i < _chain.StateCount; i++)
        {
            for (int j = 0; j < _chain.StateCount; j++)
            {
                var issues = result.ForTransitionCell(i, j).ToList();
                var cell = this[j, i];
                bool isZero = Equals(cell.Value, "0");
                ApplyCellStyle(cell.Style, issues, normalBack: i == j ? Theme.DiagonalBack : Theme.Surface,
                    normalFore: isZero ? Theme.ZeroText : SystemColors.ControlText);
                cell.ToolTipText = issues.Count > 0
                    ? string.Join(Environment.NewLine, issues.Select(x => x.Message))
                    : $"P({Theme.DisplayName(_chain.States[i], i)} → {Theme.DisplayName(_chain.States[j], j)})";
            }

            var rowIssues = result.ForTransitionRow(i).ToList();
            bool rowHasCellErrors = Enumerable.Range(0, _chain.StateCount).Any(j => result.ForTransitionCell(i, j).Any(x => x.IsError));
            var sumCell = this[SumColumnIndex, i];
            sumCell.Style.ForeColor = rowIssues.Count > 0 ? Theme.ErrorText : rowHasCellErrors ? Theme.MutedText : Theme.SuccessText;
            sumCell.Style.BackColor = rowIssues.Count > 0 ? Theme.ErrorBack : Theme.HeaderBack;
            sumCell.Style.SelectionBackColor = sumCell.Style.BackColor;
            sumCell.Style.SelectionForeColor = sumCell.Style.ForeColor;
            sumCell.ToolTipText = rowIssues.Count > 0
                ? string.Join(Environment.NewLine, rowIssues.Select(x => x.Message))
                : rowHasCellErrors ? "Fix the highlighted cells in this row first." : "Row sums to 1.";

            bool rowHasProblems = rowIssues.Count > 0 || rowHasCellErrors;
            Rows[i].HeaderCell.Style.ForeColor = rowHasProblems ? Theme.ErrorText : Theme.HeaderFore;
        }
    }

    /// <summary>Shared colouring rule for error / warning / normal cells (also used by the states grid).</summary>
    internal static void ApplyCellStyle(DataGridViewCellStyle style, IReadOnlyCollection<ValidationIssue> issues, Color normalBack, Color normalFore)
    {
        bool hasError = issues.Any(x => x.IsError);
        bool hasWarning = !hasError && issues.Count > 0;

        style.BackColor = hasError ? Theme.ErrorBack : hasWarning ? Theme.WarningBack : normalBack;
        style.SelectionBackColor = hasError ? Theme.ErrorSelectionBack : hasWarning ? Theme.WarningSelectionBack : Theme.SelectionBack;
        style.ForeColor = hasError ? Theme.ErrorText : hasWarning ? Theme.WarningText : normalFore;
        style.SelectionForeColor = hasError ? Theme.ErrorText : Color.Black;
    }

    /// <summary>Selects and scrolls to P[row, column].</summary>
    public void FocusCell(int row, int column)
    {
        if (row < 0 || row >= RowCount || column < 0 || column >= ColumnCount) return;
        Focus();
        ClearSelection();
        CurrentCell = this[column, row];
        CurrentCell.Selected = true;
    }

    // ------------------------------------------------------------------ editing

    protected override void OnCellValueChanged(DataGridViewCellEventArgs e)
    {
        base.OnCellValueChanged(e);
        if (_updating || !IsEditableCell(e.RowIndex, e.ColumnIndex)) return;

        Commit(e.RowIndex, e.ColumnIndex, Convert.ToString(this[e.ColumnIndex, e.RowIndex].Value) ?? string.Empty);
        InputCommitted?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (!IsCurrentCellInEditMode)
        {
            if (e.KeyCode == Keys.Delete && e.Modifiers == Keys.None)
            {
                CommitMany(SelectedCells.Cast<DataGridViewCell>().Select(c => (c.RowIndex, c.ColumnIndex, "0")));
                e.Handled = true;
                return;
            }
            if (e.KeyCode == Keys.V && e.Modifiers == Keys.Control)
            {
                PasteFromClipboard();
                e.Handled = true;
                return;
            }
        }
        base.OnKeyDown(e);
    }

    /// <summary>
    /// Pastes tab/newline separated text starting at the current cell. A single copied value is
    /// written into every selected cell (spreadsheet behaviour). Cells beyond the matrix are ignored.
    /// </summary>
    private void PasteFromClipboard()
    {
        if (_chain is null || CurrentCell is null || !Clipboard.ContainsText()) return;

        string[][] block = Clipboard.GetText()
            .Replace("\r\n", "\n")
            .TrimEnd('\n')
            .Split('\n')
            .Select(line => line.Split('\t'))
            .ToArray();

        var edits = new List<(int Row, int Column, string Text)>();
        if (block.Length == 1 && block[0].Length == 1)
        {
            foreach (DataGridViewCell cell in SelectedCells)
                edits.Add((cell.RowIndex, cell.ColumnIndex, block[0][0]));
        }
        else
        {
            for (int r = 0; r < block.Length; r++)
                for (int c = 0; c < block[r].Length; c++)
                    edits.Add((CurrentCell.RowIndex + r, CurrentCell.ColumnIndex + c, block[r][c]));
        }
        CommitMany(edits);
    }

    /// <summary>Applies several edits as one batched model update.</summary>
    private void CommitMany(IEnumerable<(int Row, int Column, string Text)> edits)
    {
        if (_chain is null) return;
        _chain.BeginUpdate();
        try
        {
            foreach (var (row, column, text) in edits)
                if (IsEditableCell(row, column))
                    Commit(row, column, text);
        }
        finally
        {
            _chain.EndUpdate();
        }
        InputCommitted?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// Stores a parsed value in the model, or keeps unparseable text as pending input.
    /// The model value is left untouched in the latter case.
    /// </summary>
    private void Commit(int row, int column, string text)
    {
        Guid from = _chain!.States[row].Id, to = _chain.States[column].Id;
        if (ProbabilityText.TryParse(text, out double value, out _))
        {
            _pending!.ClearTransition(from, to);
            _chain.SetTransitionProbability(row, column, value);
        }
        else
        {
            _pending!.SetTransition(from, to, text);
        }
    }

    private bool IsEditableCell(int row, int column)
        => _chain is not null && row >= 0 && column >= 0 && row < _chain.StateCount && column < _chain.StateCount;
}
