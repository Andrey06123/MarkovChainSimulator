using System.Globalization;
using MarkovStudio.Models;
using MarkovStudio.Simulation;
using MarkovStudio.Visualization.Charts;

namespace MarkovStudio.UI.Simulation;

/// <summary>
/// Mathematical simulation: shows π(n) = π(0) × Pⁿ step by step as a table and a line chart.
/// </summary>
/// <remarks>
/// <para>
/// The panel owns a <see cref="MarkovChainSimulator"/> created from a snapshot of the chain. Any
/// change to P, π(0) or the set of states makes that snapshot stale, so the simulation restarts from
/// π(0) as soon as the edited chain is valid again; renaming a state only relabels the output.
/// </para>
/// <para>The table uses <see cref="DataGridView.VirtualMode"/>, so thousands of steps stay fast.</para>
/// </remarks>
internal sealed class DistributionSimulationPanel : UserControl
{
    private const string ProbabilityFormat = "0.000000";

    private readonly MarkovChain _chain;
    private readonly IChainValidationSource _validation;
    private MarkovChainSimulator? _simulator;

    private bool _simulationStale = true;
    private bool _columnsStale = true;
    private string? _notice;

    private readonly NumericUpDown _stepsInput = new() { Minimum = 1, Maximum = 10_000, Value = 20, Width = 80, TextAlign = HorizontalAlignment.Right };
    private readonly Button _stepButton = CreateButton("Step ▸", "Advance one transition: π(n+1) = π(n) × P");
    private readonly Button _runButton = CreateButton("Run steps", "Advance the chosen number of transitions");
    private readonly Button _resetButton = CreateButton("Reset", "Return to π(0)");
    private readonly Label _banner = CreateBanner();
    private readonly Label _status = new() { Dock = DockStyle.Bottom, Height = 46, Padding = new Padding(12, 4, 12, 4), ForeColor = Theme.HeaderFore, BackColor = Theme.Surface };
    private readonly DataGridView _table = new() { Dock = DockStyle.Fill, VirtualMode = true, ReadOnly = true };
    private readonly LineChartControl _chart = new()
    {
        Dock = DockStyle.Fill,
        XAxisTitle = "Step n",
        YAxisTitle = "Probability π(n)",
        HoverTitleFormat = "n = {0}",
        EmptyMessage = "Fix the chain in the Editor tab to simulate it.",
    };

    public DistributionSimulationPanel(MarkovChain chain, IChainValidationSource validation)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
        _validation = validation ?? throw new ArgumentNullException(nameof(validation));
        BackColor = Theme.Background;

        BuildLayout();

        _chain.Changed += OnChainChanged;
        _validation.ValidationChanged += OnValidationChanged;
        _stepButton.Click += (_, _) => Advance(1);
        _runButton.Click += (_, _) => Advance((int)_stepsInput.Value);
        _resetButton.Click += (_, _) => { _simulator?.Reset(); _notice = null; RefreshResults(); };
        _table.CellValueNeeded += OnCellValueNeeded;

        OnValidationChanged(this, EventArgs.Empty);
    }

    // ================================================================== layout

    private void BuildLayout()
    {
        var controls = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(10, 8, 10, 4),
            BackColor = Theme.Surface,
            WrapContents = false,
        };
        controls.Controls.Add(new Label { Text = "Steps:", AutoSize = true, Margin = new Padding(0, 7, 4, 0), ForeColor = Theme.MutedText });
        controls.Controls.Add(_stepsInput);
        _stepsInput.Margin = new Padding(0, 3, 12, 0);
        controls.Controls.Add(_stepButton);
        controls.Controls.Add(_runButton);
        controls.Controls.Add(_resetButton);
        controls.Controls.Add(new Label
        {
            Text = "π(n) = π(0) × Pⁿ, computed one step at a time as π(n+1) = π(n) × P.",
            AutoSize = true,
            Margin = new Padding(16, 7, 0, 0),
            ForeColor = Theme.MutedText,
        });

        Theme.StyleGrid(_table);
        _table.RowHeadersVisible = false;
        _table.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _table.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

        var split = new SplitContainer { Dock = DockStyle.Fill, FixedPanel = FixedPanel.Panel1, BackColor = Theme.Border, SplitterWidth = 1 };
        var tableHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
        tableHost.Controls.Add(_table);
        split.Panel1.Controls.Add(tableHost);
        split.Panel2.Controls.Add(_chart);
        HandleCreated += (_, _) =>
        {
            split.Panel1MinSize = 280;
            split.SplitterDistance = Math.Clamp(split.Width * 2 / 5, 280, 620);
        };

        Controls.Add(split);
        Controls.Add(_status);
        Controls.Add(_banner);
        Controls.Add(controls);
    }

    internal static Button CreateButton(string text, string tip)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 30,
            Margin = new Padding(0, 0, 6, 0),
            FlatStyle = FlatStyle.System,
        };
        new ToolTip().SetToolTip(button, tip);
        return button;
    }

    internal static Label CreateBanner() => new()
    {
        Dock = DockStyle.Top,
        Height = 32,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(12, 0, 0, 0),
        BackColor = Theme.WarningBack,
        ForeColor = Theme.WarningText,
        Visible = false,
    };

    // ================================================================== model → view

    private void OnChainChanged(object? sender, MarkovChainChangedEventArgs e)
    {
        if (e.Has(MarkovChainChangeKind.Structure | MarkovChainChangeKind.Transitions | MarkovChainChangeKind.InitialDistribution))
            _simulationStale = true;
        if (e.Has(MarkovChainChangeKind.Structure | MarkovChainChangeKind.StateDetails))
            _columnsStale = true;
    }

    /// <summary>Called after every processed edit: (re)creates the simulator when the chain is valid.</summary>
    private void OnValidationChanged(object? sender, EventArgs e)
    {
        var validation = _validation.Validation;
        bool usable = validation.IsValid && _chain.StateCount > 0;

        _banner.Visible = !usable;
        _banner.Text = $"⚠  The chain is not valid ({validation.Summary}). Fix it in the Editor tab to run the simulation.";
        _stepButton.Enabled = _runButton.Enabled = _resetButton.Enabled = _stepsInput.Enabled = usable;

        if (!usable)
        {
            _simulator = null;
            _simulationStale = true;
            _columnsStale = true;
        }
        else if (_simulator is null || _simulationStale)
        {
            bool restarted = _simulator is { CurrentStep: > 0 }; // only mention it if results were discarded
            _simulator = MarkovChainSimulator.FromChain(_chain);
            _simulationStale = false;
            _columnsStale = true;
            _notice = restarted ? "The chain changed, so the simulation restarted from π(0)." : null;
        }

        if (_columnsStale) RebuildColumns();
        RefreshResults();
    }

    private void RebuildColumns()
    {
        _columnsStale = false;
        _table.Columns.Clear();
        _table.RowCount = 0;
        if (_simulator is null) return;

        AddColumn("n", 50, DataGridViewContentAlignment.MiddleCenter);
        for (int i = 0; i < _chain.StateCount; i++)
            AddColumn(Theme.DisplayName(_chain.States[i], i), 96, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Σ", 96, DataGridViewContentAlignment.MiddleRight);
        AddColumn("Δ (TV)", 90, DataGridViewContentAlignment.MiddleRight).ToolTipText =
            "Total variation distance ½·Σ|π(n) − π(n−1)|: how much the distribution changed in this step.";
    }

    private DataGridViewColumn AddColumn(string header, int minWidth, DataGridViewContentAlignment alignment)
    {
        var column = new DataGridViewTextBoxColumn
        {
            HeaderText = header,
            MinimumWidth = minWidth,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = new DataGridViewCellStyle { Alignment = alignment, Font = Theme.NumberFont },
        };
        _table.Columns.Add(column);
        return column;
    }

    private void OnCellValueNeeded(object? sender, DataGridViewCellValueEventArgs e)
    {
        if (_simulator is null || e.RowIndex >= _simulator.History.Count) return;
        var distribution = _simulator.History[e.RowIndex];
        int k = distribution.Count;

        e.Value = e.ColumnIndex switch
        {
            0 => e.RowIndex.ToString(CultureInfo.InvariantCulture),
            _ when e.ColumnIndex <= k => distribution[e.ColumnIndex - 1].ToString(ProbabilityFormat, CultureInfo.InvariantCulture),
            _ when e.ColumnIndex == k + 1 => distribution.Sum.ToString(ProbabilityFormat, CultureInfo.InvariantCulture),
            _ => e.RowIndex == 0 ? "—" : _simulator.ChangeAt(e.RowIndex).ToString("0.0E+0", CultureInfo.InvariantCulture),
        };
    }

    private void Advance(int steps)
    {
        if (_simulator is null) return;
        try
        {
            _simulator.Run(steps);
            _notice = null;
        }
        catch (ArgumentOutOfRangeException ex)
        {
            MessageBox.Show(this, ex.Message, "Simulation limit", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        RefreshResults();
    }

    private void RefreshResults()
    {
        if (_simulator is null)
        {
            _table.RowCount = 0;
            _chart.SetData([]);
            _status.Text = string.Empty;
            return;
        }

        var history = _simulator.History;
        _table.RowCount = history.Count;
        _table.Invalidate();
        ScrollToLastRow();

        // Most important states for the chart = highest probability reached at any step.
        var names = _chain.States.Select((s, i) => Theme.DisplayName(s, i)).ToList();
        var groups = StateSeries.Assign(names, i => history.Max(d => d[i]));
        _chart.SetData(groups
            .Select(group => new LineSeries(group.Name, group.Color, history.Select(group.ValueOf).ToArray()))
            .ToList());

        _status.Text = BuildStatus();
    }

    /// <summary>
    /// Shows the newest step. DataGridView throws ("No room is available to display rows") when it
    /// has no visible area yet, e.g. while the main window is still being constructed; scrolling is
    /// skipped then, as there is nothing to scroll.
    /// </summary>
    private void ScrollToLastRow()
    {
        if (_table.RowCount == 0 || !_table.IsHandleCreated || _table.DisplayRectangle.Height <= _table.ColumnHeadersHeight)
            return;
        try
        {
            _table.FirstDisplayedScrollingRowIndex = _table.RowCount - 1;
        }
        catch (InvalidOperationException)
        {
            // Not enough room to display a row (e.g. during layout); harmless.
        }
    }

    private string BuildStatus()
    {
        var simulator = _simulator!;
        var culture = CultureInfo.InvariantCulture;
        int n = simulator.CurrentStep;
        var parts = new List<string> { string.Create(culture, $"n = {n:N0}") };

        if (n > 0)
        {
            parts.Add(string.Create(culture, $"last change Δ = {simulator.ChangeAt(n):0.0E+0}"));
            parts.Add(simulator.StableSince() is int since
                ? string.Create(culture, $"stable since step {since:N0} (Δ ≤ 1e-10)")
                : "still changing");

            // Cross-check the iterative result against a direct matrix power.
            var direct = simulator.ComputeDirect(n);
            double error = Enumerable.Range(0, direct.Count).Max(i => Math.Abs(direct[i] - simulator.Current[i]));
            parts.Add(string.Create(culture, $"|π(0)·Pⁿ − iterative| ≤ {error:0.0E+0}"));
        }

        string line = string.Join("   ·   ", parts);
        return _notice is null ? line : line + Environment.NewLine + _notice;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _chain.Changed -= OnChainChanged;
            _validation.ValidationChanged -= OnValidationChanged;
        }
        base.Dispose(disposing);
    }
}
