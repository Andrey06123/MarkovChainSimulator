using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.UI.Editor;

/// <summary>
/// The Markov chain editor: chain metadata, the states table (names + π₀), the transition matrix
/// and a live list of validation problems.
/// </summary>
/// <remarks>
/// <para>
/// Data flow is one-directional: user edits are written to the <see cref="MarkovChain"/>; the
/// chain raises <c>Changed</c>; the view then re-reads the model and re-validates. Refreshes are
/// coalesced and deferred with <see cref="Control.BeginInvoke(Delegate)"/> so that grids are
/// never rebuilt while they are still inside their own edit-commit event (which WinForms forbids).
/// </para>
/// <para>
/// <see cref="Validation"/> combines model validation with editor-only input errors (text that
/// could not be parsed), so other views can tell whether the current chain is usable.
/// </para>
/// </remarks>
internal sealed class EditorView : UserControl, IChainValidationSource
{
    private readonly MarkovChain _chain;
    private readonly PendingInput _pending = new();

    private readonly TextBox _nameBox = new() { Dock = DockStyle.Fill, Font = Theme.SectionFont };
    private readonly TextBox _descriptionBox = new() { Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical };
    private readonly StateTableGrid _statesGrid = new() { Dock = DockStyle.Fill };
    private readonly TransitionMatrixGrid _matrixGrid = new() { Dock = DockStyle.Fill };
    private readonly ValidationPanel _validationPanel = new() { Dock = DockStyle.Fill };
    private readonly Label _initialSumLabel = new() { Dock = DockStyle.Bottom, Height = 28, TextAlign = ContentAlignment.MiddleRight, Font = Theme.UiBoldFont };
    private readonly Label _emptyHint = new()
    {
        Text = "This chain has no states yet.\r\nClick “Add state” to create the first one.",
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.MutedText,
        BackColor = Theme.Surface,
        Visible = false,
    };

    private readonly SplitContainer _verticalSplit = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2 };
    private readonly SplitContainer _horizontalSplit = new() { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1 };

    private ToolStripButton _insertButton = null!, _removeButton = null!, _normalizeButton = null!,
        _completeButton = null!, _startHereButton = null!, _uniformButton = null!;

    /// <summary>Which grid the user last worked in; decides which "selected state" toolbar actions use.</summary>
    private DataGridView _lastActiveGrid;

    private bool _refreshScheduled;
    private bool _structureDirty = true;
    private bool _updatingMetadata;
    private int _focusNameAfterRefresh = -1;

    public EditorView(MarkovChain chain)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
        _lastActiveGrid = _statesGrid;
        BackColor = Theme.Background;
        Font = Theme.UiFont;

        BuildLayout();
        WireEvents();

        _statesGrid.Bind(_chain, _pending);
        _matrixGrid.Bind(_chain, _pending);
        RefreshNow();
    }

    /// <summary>Latest combined validation (model rules + unparseable input).</summary>
    public ValidationResult Validation { get; private set; } = ValidationResult.Empty;

    /// <summary>Raised whenever <see cref="Validation"/> has been recomputed.</summary>
    public event EventHandler? ValidationChanged;

    /// <summary>Raised when the user asks to build the chain from observed data (handled by the main form).</summary>
    public event EventHandler? EstimateFromDataRequested;

    /// <summary>True when some cell holds text that is not a number (and therefore is not in the model).</summary>
    public bool HasPendingInput => !_pending.IsEmpty;

    /// <summary>Discards unparsed cell text, e.g. when a different chain is loaded.</summary>
    public void ClearPendingInput()
    {
        _pending.Clear();
        _structureDirty = true;
        ScheduleRefresh();
    }

    // ================================================================== layout

    private void BuildLayout()
    {
        // ---- metadata (name + description) --------------------------------------------
        var metadata = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 92,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(12, 10, 12, 4),
            BackColor = Theme.Surface,
        };
        metadata.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112));
        metadata.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        metadata.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        metadata.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        metadata.Controls.Add(CreateFieldLabel("Chain name"), 0, 0);
        metadata.Controls.Add(_nameBox, 1, 0);
        metadata.Controls.Add(CreateFieldLabel("Description"), 0, 1);
        metadata.Controls.Add(_descriptionBox, 1, 1);

        // ---- left: states ---------------------------------------------------------------
        var statesPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 6, 0) };
        var statesGridHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Surface };
        statesGridHost.Controls.Add(_statesGrid);
        statesPanel.Controls.Add(statesGridHost);
        statesPanel.Controls.Add(_initialSumLabel);
        statesPanel.Controls.Add(Theme.CreateHint("Double-click a name to rename. π₀ is the starting distribution."));
        statesPanel.Controls.Add(Theme.CreateSectionHeader("States"));

        // ---- right: transition matrix -------------------------------------------------
        var matrixPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 6, 12, 0) };
        var matrixGridHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Surface };
        matrixGridHost.Controls.Add(_matrixGrid);
        matrixGridHost.Controls.Add(_emptyHint);
        matrixPanel.Controls.Add(matrixGridHost);
        matrixPanel.Controls.Add(Theme.CreateHint(
            "Row = current state, column = next state. Enter 0.25, 1/4 or 25%. Del sets 0 · Ctrl+V pastes from Excel."));
        matrixPanel.Controls.Add(Theme.CreateSectionHeader("Transition matrix P"));

        _horizontalSplit.Panel1.Controls.Add(statesPanel);
        _horizontalSplit.Panel2.Controls.Add(matrixPanel);

        var problemsHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 0, 12, 10) };
        problemsHost.Controls.Add(_validationPanel);
        _verticalSplit.Panel1.Controls.Add(_horizontalSplit);
        _verticalSplit.Panel2.Controls.Add(problemsHost);

        Controls.Add(_verticalSplit);
        Controls.Add(metadata);
        Controls.Add(BuildToolbar());
    }

    private ToolStrip BuildToolbar()
    {
        var toolbar = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Padding = new Padding(8, 4, 8, 4),
            BackColor = Theme.Surface,
            RenderMode = ToolStripRenderMode.System,
        };

        ToolStripButton Button(string text, string tip, EventHandler onClick)
        {
            var button = new ToolStripButton(text) { ToolTipText = tip, DisplayStyle = ToolStripItemDisplayStyle.Text, Padding = new Padding(4, 2, 4, 2) };
            button.Click += onClick;
            toolbar.Items.Add(button);
            return button;
        }

        Button("＋ Add state", "Add a new state at the end (adds a matrix row and column).", (_, _) => AddState(_chain.StateCount));
        _insertButton = Button("Insert before", "Insert a new state before the selected one.", (_, _) => AddState(SelectedStateIndex));
        _removeButton = Button("✕ Remove", "Remove the selected state with its row and column.", (_, _) => RemoveSelectedState());
        toolbar.Items.Add(new ToolStripSeparator());
        _normalizeButton = Button("Normalise row", "Scale the selected row so it sums to 1, keeping its proportions.", (_, _) => NormalizeSelectedRow());
        _completeButton = Button("Complete row", "Set the self-loop P(i → i) to the probability left over so the row sums to 1.", (_, _) => CompleteSelectedRow());
        toolbar.Items.Add(new ToolStripSeparator());
        _uniformButton = Button("Uniform π₀", "Start in every state with equal probability.", (_, _) => SetUniformInitial());
        _startHereButton = Button("Start in selected", "Start in the selected state with probability 1.", (_, _) => StartInSelectedState());
        toolbar.Items.Add(new ToolStripSeparator());
        Button("From data…", "Build a new chain by estimating probabilities from observed sequences or a table of transition counts.",
            (_, _) => EstimateFromDataRequested?.Invoke(this, EventArgs.Empty));

        return toolbar;
    }

    private static Label CreateFieldLabel(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleLeft,
        ForeColor = Theme.MutedText,
    };

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        // Splitter distances can only be set once the control has a real size.
        _verticalSplit.Panel2MinSize = 110;
        _verticalSplit.SplitterDistance = Math.Max(_verticalSplit.Panel1MinSize, _verticalSplit.Height - 170);
        _horizontalSplit.Panel1MinSize = 260;
        _horizontalSplit.SplitterDistance = Math.Clamp(Width * 2 / 5, 260, 520);
    }

    // ================================================================== events

    private void WireEvents()
    {
        _chain.Changed += OnChainChanged;

        _statesGrid.InputCommitted += (_, _) => ScheduleRefresh();
        _matrixGrid.InputCommitted += (_, _) => ScheduleRefresh();
        _statesGrid.Enter += (_, _) => { _lastActiveGrid = _statesGrid; UpdateCommandStates(); };
        _matrixGrid.Enter += (_, _) => { _lastActiveGrid = _matrixGrid; UpdateCommandStates(); };
        _statesGrid.CurrentCellChanged += (_, _) => UpdateCommandStates();
        _matrixGrid.CurrentCellChanged += (_, _) => UpdateCommandStates();

        _nameBox.TextChanged += (_, _) => { if (!_updatingMetadata) _chain.Name = _nameBox.Text; };
        _descriptionBox.TextChanged += (_, _) => { if (!_updatingMetadata) _chain.Description = _descriptionBox.Text; };

        _validationPanel.IssueActivated += (_, issue) => NavigateTo(issue);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _chain.Changed -= OnChainChanged;
        base.Dispose(disposing);
    }

    private void OnChainChanged(object? sender, MarkovChainChangedEventArgs e)
    {
        if (e.Has(MarkovChainChangeKind.Structure))
            _structureDirty = true;
        ScheduleRefresh();
    }

    /// <summary>Coalesces many change notifications into a single deferred refresh.</summary>
    private void ScheduleRefresh()
    {
        if (_refreshScheduled) return;
        if (!IsHandleCreated)
        {
            RefreshNow();
            return;
        }
        _refreshScheduled = true;
        BeginInvoke((MethodInvoker)RefreshNow);
    }

    /// <summary>Re-reads the whole model into the view and re-validates.</summary>
    private void RefreshNow()
    {
        _refreshScheduled = false;
        _pending.Prune(_chain);

        if (_structureDirty)
        {
            _structureDirty = false;
            _statesGrid.RebuildStructure();
            _matrixGrid.RebuildStructure();
        }
        else
        {
            _statesGrid.RefreshValues();
            _matrixGrid.RefreshHeaders();
            _matrixGrid.RefreshValues();
        }

        RefreshMetadata();
        bool hasStates = _chain.StateCount > 0;
        _emptyHint.Visible = !hasStates;
        _matrixGrid.Visible = hasStates;

        Validation = MarkovChainValidator.Default.Validate(_chain).Combine(_pending.CreateIssues(_chain));
        _statesGrid.ApplyValidation(Validation);
        _matrixGrid.ApplyValidation(Validation);
        _validationPanel.ShowResult(Validation);
        RefreshInitialSum();
        UpdateCommandStates();

        if (_focusNameAfterRefresh >= 0)
        {
            int row = _focusNameAfterRefresh;
            _focusNameAfterRefresh = -1;
            _statesGrid.FocusCell(row, StateTableGrid.NameColumn, beginEdit: true);
        }

        ValidationChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RefreshMetadata()
    {
        _updatingMetadata = true;
        try
        {
            // Only assign when different, so the caret does not jump while the user types.
            if (_nameBox.Text != _chain.Name) _nameBox.Text = _chain.Name;
            if (_descriptionBox.Text != _chain.Description) _descriptionBox.Text = _chain.Description;
        }
        finally
        {
            _updatingMetadata = false;
        }
    }

    private void RefreshInitialSum()
    {
        if (_chain.StateCount == 0)
        {
            _initialSumLabel.Text = string.Empty;
            return;
        }

        var distributionIssues = Validation.ForInitialDistribution().ToList();
        bool cellProblems = Enumerable.Range(0, _chain.StateCount).Any(i => Validation.ForInitialProbability(i).Any(x => x.IsError));
        double sum = _chain.GetInitialDistribution().Sum;

        _initialSumLabel.Text = cellProblems && !double.IsFinite(sum)
            ? "Σ π₀ = —"
            : $"Σ π₀ = {ProbabilityText.Format(Math.Round(sum, 10))} {(distributionIssues.Count == 0 && !cellProblems ? "✓" : "✗")}";
        _initialSumLabel.ForeColor = distributionIssues.Count > 0 || cellProblems ? Theme.ErrorText : Theme.SuccessText;
    }

    // ================================================================== commands

    /// <summary>State selected in whichever grid the user last used, or -1.</summary>
    private int SelectedStateIndex
    {
        get
        {
            int index = _lastActiveGrid == _matrixGrid ? _matrixGrid.CurrentStateIndex : _statesGrid.CurrentStateIndex;
            return index >= 0 && index < _chain.StateCount ? index : -1;
        }
    }

    private void UpdateCommandStates()
    {
        bool hasSelection = SelectedStateIndex >= 0;
        _insertButton.Enabled = hasSelection;
        _removeButton.Enabled = hasSelection;
        _normalizeButton.Enabled = hasSelection;
        _completeButton.Enabled = hasSelection;
        _startHereButton.Enabled = hasSelection;
        _uniformButton.Enabled = _chain.StateCount > 0;
    }

    private void AddState(int index)
    {
        if (index < 0) index = _chain.StateCount;
        _chain.InsertState(index);
        _focusNameAfterRefresh = index; // let the user type the name straight away
    }

    private void RemoveSelectedState()
    {
        int index = SelectedStateIndex;
        if (index < 0) return;

        var state = _chain.States[index];
        string name = Theme.DisplayName(state, index);
        var predecessors = _chain.GetPredecessors(index).Select(i => Theme.DisplayName(_chain.States[i], i)).ToList();
        double initial = _chain.GetInitialProbability(index);

        // Removing a state discards probability mass. That is allowed, but never silently.
        if (predecessors.Count > 0 || initial != 0)
        {
            var consequences = new List<string>();
            if (predecessors.Count > 0)
                consequences.Add($"• These rows will no longer sum to 1: {string.Join(", ", predecessors)}.");
            if (initial != 0)
                consequences.Add($"• The initial distribution will lose {ProbabilityText.Format(initial)}.");

            var answer = MessageBox.Show(this,
                $"Remove state “{name}”?\n\n{string.Join("\n", consequences)}\n\nYou will need to fix these probabilities afterwards.",
                "Remove state", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.OK) return;
        }

        _chain.RemoveState(index);
    }

    private void NormalizeSelectedRow()
    {
        int index = SelectedStateIndex;
        if (index < 0 || RowHasUnparsedInput(index, "Normalise row")) return;
        if (!_chain.TryNormalizeRow(index, out string? error))
            ShowCommandError("Normalise row", error);
    }

    private void CompleteSelectedRow()
    {
        int index = SelectedStateIndex;
        if (index < 0 || RowHasUnparsedInput(index, "Complete row")) return;
        if (!_chain.TryCompleteRowWithSelfLoop(index, out string? error))
            ShowCommandError("Complete row", error);
    }

    /// <summary>Row commands work on model values, so they refuse rows whose cells still contain unparsed text.</summary>
    private bool RowHasUnparsedInput(int row, string title)
    {
        var from = _chain.States[row].Id;
        bool hasPending = _chain.States.Any(to => _pending.TryGetTransition(from, to.Id, out _));
        if (hasPending)
            ShowCommandError(title, $"Row “{Theme.DisplayName(_chain.States[row], row)}” contains text that is not a number. Fix the highlighted cells first.");
        return hasPending;
    }

    private void SetUniformInitial()
    {
        // An explicit choice of π₀ replaces any unparsed π₀ text.
        ClearPendingInitial();
        _chain.SetUniformInitialDistribution();
    }

    private void StartInSelectedState()
    {
        int index = SelectedStateIndex;
        if (index < 0) return;
        ClearPendingInitial();
        _chain.SetInitialState(index);
    }

    private void ClearPendingInitial()
    {
        foreach (var state in _chain.States) _pending.ClearInitial(state.Id);
        ScheduleRefresh();
    }

    private void ShowCommandError(string title, string? message)
        => MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Information);

    /// <summary>Selects the cell a validation finding refers to.</summary>
    private void NavigateTo(ValidationIssue issue)
    {
        int row = issue.Row ?? 0;
        switch (issue.Target)
        {
            case ValidationTarget.TransitionCell:
                _matrixGrid.FocusCell(row, issue.Column ?? 0);
                break;
            case ValidationTarget.TransitionRow:
                _matrixGrid.FocusCell(row, _chain.StateCount); // the Σ cell of that row
                break;
            case ValidationTarget.StateName:
                _statesGrid.FocusCell(row, StateTableGrid.NameColumn);
                break;
            case ValidationTarget.InitialProbability:
                _statesGrid.FocusCell(row, StateTableGrid.InitialColumn);
                break;
            case ValidationTarget.InitialDistribution:
                _statesGrid.FocusCell(0, StateTableGrid.InitialColumn);
                break;
        }
    }
}
