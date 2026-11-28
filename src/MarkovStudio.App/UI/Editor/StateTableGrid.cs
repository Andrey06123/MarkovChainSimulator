using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.UI.Editor;

/// <summary>
/// Grid listing the states: number, name, description and initial probability π₀.
/// Renaming a state here immediately renames the matrix row/column headers.
/// </summary>
internal sealed class StateTableGrid : DataGridView
{
    public const int IndexColumn = 0;
    public const int NameColumn = 1;
    public const int DescriptionColumn = 2;
    public const int InitialColumn = 3;

    private MarkovChain? _chain;
    private PendingInput? _pending;
    private bool _updating;

    public StateTableGrid()
    {
        DoubleBuffered = true;
        Theme.StyleGrid(this);
        RowHeadersVisible = false;
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        SelectionMode = DataGridViewSelectionMode.CellSelect;
        MultiSelect = false;

        Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "#",
            ReadOnly = true,
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = 40,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleCenter,
                ForeColor = Theme.MutedText,
                BackColor = Theme.HeaderBack,
                SelectionBackColor = Theme.HeaderBack,
                SelectionForeColor = Theme.MutedText,
            },
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Name",
            FillWeight = 110,
            MinimumWidth = 90,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            ValueType = typeof(string),
            DefaultCellStyle = new DataGridViewCellStyle { Font = Theme.UiBoldFont },
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Description",
            FillWeight = 160,
            MinimumWidth = 90,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            ValueType = typeof(string),
        });
        Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "π₀ (initial)",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
            Width = 100,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            ValueType = typeof(string),
            DefaultCellStyle = new DataGridViewCellStyle
            {
                Alignment = DataGridViewContentAlignment.MiddleRight,
                Font = Theme.NumberFont,
            },
        });
        Columns[InitialColumn].HeaderCell.ToolTipText = "Probability of starting in each state. The column must sum to 1.";
    }

    /// <summary>Raised after the user committed input (also when only pending text changed).</summary>
    public event EventHandler? InputCommitted;

    /// <summary>Index of the state in the current row, or -1.</summary>
    public int CurrentStateIndex => CurrentCell?.RowIndex ?? -1;

    public void Bind(MarkovChain chain, PendingInput pending)
    {
        _chain = chain;
        _pending = pending;
        RebuildStructure();
    }

    /// <summary>Recreates one row per state.</summary>
    public void RebuildStructure()
    {
        if (_chain is null) return;
        var previous = CurrentCell is { } cell ? (cell.RowIndex, cell.ColumnIndex) : (-1, -1);

        _updating = true;
        try
        {
            Rows.Clear();
            if (_chain.StateCount > 0) Rows.Add(_chain.StateCount);
            RefreshValues();

            int row = Math.Min(previous.Item1, RowCount - 1);
            if (row >= 0 && previous.Item2 >= 0)
                CurrentCell = this[previous.Item2, row];
        }
        finally
        {
            _updating = false;
        }
    }

    /// <summary>Writes names, descriptions and π₀ values (or pending raw text) into the cells.</summary>
    public void RefreshValues()
    {
        if (_chain is null || _pending is null || RowCount != _chain.StateCount) return;

        bool wasUpdating = _updating;
        _updating = true;
        try
        {
            for (int i = 0; i < _chain.StateCount; i++)
            {
                var state = _chain.States[i];
                SetIfNotEditing(i, IndexColumn, (i + 1).ToString());
                SetIfNotEditing(i, NameColumn, state.Name);
                SetIfNotEditing(i, DescriptionColumn, state.Description);
                SetIfNotEditing(i, InitialColumn, _pending.TryGetInitial(state.Id, out string raw)
                    ? raw
                    : ProbabilityText.Format(_chain.GetInitialProbability(i)));
            }
        }
        finally
        {
            _updating = wasUpdating;
        }
    }

    /// <summary>Highlights invalid names and initial probabilities.</summary>
    public void ApplyValidation(ValidationResult result)
    {
        if (_chain is null || RowCount != _chain.StateCount) return;

        for (int i = 0; i < _chain.StateCount; i++)
        {
            var nameIssues = result.ForStateName(i).ToList();
            var nameCell = this[NameColumn, i];
            TransitionMatrixGrid.ApplyCellStyle(nameCell.Style, nameIssues, Theme.Surface, SystemColors.ControlText);
            nameCell.ToolTipText = string.Join(Environment.NewLine, nameIssues.Select(x => x.Message));

            var initialIssues = result.ForInitialProbability(i).ToList();
            var initialCell = this[InitialColumn, i];
            bool isZero = Equals(initialCell.Value, "0");
            TransitionMatrixGrid.ApplyCellStyle(initialCell.Style, initialIssues, Theme.Surface, isZero ? Theme.ZeroText : SystemColors.ControlText);
            initialCell.ToolTipText = string.Join(Environment.NewLine, initialIssues.Select(x => x.Message));
        }
    }

    /// <summary>Selects a cell; optionally starts editing it (used after adding a state).</summary>
    public void FocusCell(int row, int column, bool beginEdit = false)
    {
        if (row < 0 || row >= RowCount || column < 0 || column >= ColumnCount) return;
        Focus();
        CurrentCell = this[column, row];
        if (beginEdit) BeginEdit(selectAll: true);
    }

    protected override void OnCellValueChanged(DataGridViewCellEventArgs e)
    {
        base.OnCellValueChanged(e);
        if (_updating || _chain is null || _pending is null || e.RowIndex < 0 || e.RowIndex >= _chain.StateCount) return;

        string text = Convert.ToString(this[e.ColumnIndex, e.RowIndex].Value) ?? string.Empty;
        var state = _chain.States[e.RowIndex];

        switch (e.ColumnIndex)
        {
            case NameColumn:
                _chain.RenameState(e.RowIndex, text);
                break;
            case DescriptionColumn:
                _chain.SetStateDescription(e.RowIndex, text);
                break;
            case InitialColumn:
                if (ProbabilityText.TryParse(text, out double value, out _))
                {
                    _pending.ClearInitial(state.Id);
                    _chain.SetInitialProbability(e.RowIndex, value);
                }
                else
                {
                    _pending.SetInitial(state.Id, text);
                }
                break;
            default:
                return;
        }
        InputCommitted?.Invoke(this, EventArgs.Empty);
    }

    private void SetIfNotEditing(int row, int column, string value)
    {
        var cell = this[column, row];
        if (!cell.IsInEditMode && !Equals(cell.Value, value))
            cell.Value = value;
    }
}
