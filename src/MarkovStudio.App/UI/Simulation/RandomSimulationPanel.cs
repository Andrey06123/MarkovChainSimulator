using System.Globalization;
using System.Text;
using MarkovStudio.Models;
using MarkovStudio.Simulation;
using MarkovStudio.Visualization.Charts;

namespace MarkovStudio.UI.Simulation;

/// <summary>
/// Random (Monte Carlo) simulation: generates paths of the chain and compares observed state
/// frequencies with the theoretical probabilities.
/// </summary>
/// <remarks>
/// <para>Two comparisons are offered:</para>
/// <list type="bullet">
///   <item><description><b>Final state X(n)</b> across independent runs vs. π(n). The runs are independent,
///   so each frequency has a binomial 95 % range and Pearson's χ² test applies.</description></item>
///   <item><description><b>Time spent in each state</b> over all steps of all runs vs. the average of
///   π(0), …, π(n). Steps of one path are dependent, so only distances are reported.</description></item>
/// </list>
/// <para>Large simulations run on a background thread with progress and cancellation. Each run uses
/// a snapshot of the chain; editing P or π(0) cancels a running simulation and clears old results.</para>
/// </remarks>
internal sealed class RandomSimulationPanel : UserControl
{
    private const int MaxDisplayedPathStates = 400;

    private readonly MarkovChain _chain;
    private readonly IChainValidationSource _validation;

    private RandomSimulationResult? _result;
    private int[]? _singlePath;
    private CancellationTokenSource? _cancellation;
    private bool _resultsStale;

    /// <summary>Incremented whenever P, π(0) or the states change; results from older generations are discarded.</summary>
    private int _chainGeneration;

    private readonly NumericUpDown _stepsInput = new() { Minimum = 0, Maximum = 100_000, Value = 20, Width = 80, TextAlign = HorizontalAlignment.Right };
    private readonly NumericUpDown _runsInput = new() { Minimum = 1, Maximum = 1_000_000, Value = 1_000, Width = 90, TextAlign = HorizontalAlignment.Right, ThousandsSeparator = true };
    private readonly TextBox _seedInput = new() { Width = 80, PlaceholderText = "random" };
    private readonly Button _pathButton = DistributionSimulationPanel.CreateButton("Generate path", "Generate one random path X(0) … X(n)");
    private readonly Button _runButton = DistributionSimulationPanel.CreateButton("Run simulations", "Run many independent paths and compare frequencies with theory");
    private readonly Button _cancelButton = DistributionSimulationPanel.CreateButton("Cancel", "Stop the running simulation");
    private readonly ProgressBar _progress = new() { Width = 160, Height = 18, Visible = false };
    private readonly Label _banner = DistributionSimulationPanel.CreateBanner();

    private readonly Label _sequenceTitle = Theme.CreateSectionHeader("Generated sequence");
    private readonly TextBox _sequence = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        ScrollBars = ScrollBars.Vertical,
        BackColor = Theme.Surface,
        BorderStyle = BorderStyle.None,
        Font = new Font("Segoe UI", 10.5f),
    };
    private readonly Label _pathSummary = new() { Dock = DockStyle.Bottom, Height = 24, ForeColor = Theme.MutedText, Padding = new Padding(2, 4, 0, 0) };

    private readonly ComboBox _modeSelector = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 330 };
    private readonly DataGridView _table = new() { Dock = DockStyle.Fill, ReadOnly = true };
    private readonly BarChartControl _chart = new()
    {
        Dock = DockStyle.Fill,
        YAxisTitle = "Frequency / probability",
        EmptyMessage = "Run simulations to compare observed frequencies with theory.",
    };
    private readonly Label _statistics = new() { Dock = DockStyle.Bottom, Height = 44, Padding = new Padding(12, 4, 12, 4), BackColor = Theme.Surface, ForeColor = Theme.HeaderFore };

    public RandomSimulationPanel(MarkovChain chain, IChainValidationSource validation)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
        _validation = validation ?? throw new ArgumentNullException(nameof(validation));
        BackColor = Theme.Background;

        BuildLayout();

        _modeSelector.Items.AddRange([
            "Final state X(n) across runs  vs  π(n)",
            "Time spent in each state (all steps)  vs  mean of π(0…n)",
        ]);
        _modeSelector.SelectedIndex = 0;
        _modeSelector.SelectedIndexChanged += (_, _) => ShowComparison();

        _pathButton.Click += (_, _) => GenerateSinglePath();
        _runButton.Click += (_, _) => StartSimulations();
        _cancelButton.Click += (_, _) => _cancellation?.Cancel();
        _cancelButton.Enabled = false;

        _chain.Changed += OnChainChanged;
        _validation.ValidationChanged += OnValidationChanged;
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
        void AddLabeled(string label, Control input)
        {
            controls.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 4, 0), ForeColor = Theme.MutedText });
            input.Margin = new Padding(0, 3, 12, 0);
            controls.Controls.Add(input);
        }
        AddLabeled("Steps n:", _stepsInput);
        AddLabeled("Runs:", _runsInput);
        AddLabeled("Seed:", _seedInput);
        controls.Controls.Add(_pathButton);
        controls.Controls.Add(_runButton);
        controls.Controls.Add(_cancelButton);
        _progress.Margin = new Padding(8, 8, 0, 0);
        controls.Controls.Add(_progress);

        // Sequence area
        var sequencePanel = new Panel { Dock = DockStyle.Top, Height = 138, Padding = new Padding(12, 4, 12, 4) };
        var sequenceHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Surface, Padding = new Padding(6) };
        sequenceHost.Controls.Add(_sequence);
        sequencePanel.Controls.Add(sequenceHost);
        sequencePanel.Controls.Add(_pathSummary);
        sequencePanel.Controls.Add(_sequenceTitle);

        // Comparison area
        var comparisonHeader = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 36, Padding = new Padding(10, 4, 10, 0), WrapContents = false };
        comparisonHeader.Controls.Add(new Label { Text = "Compare", AutoSize = true, Font = Theme.SectionFont, ForeColor = Theme.HeaderFore, Margin = new Padding(0, 3, 8, 0) });
        _modeSelector.Margin = new Padding(0, 3, 0, 0);
        comparisonHeader.Controls.Add(_modeSelector);

        Theme.StyleGrid(_table);
        _table.RowHeadersVisible = false;
        _table.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _table.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        string[] headers = ["State", "Observed", "Frequency", "Theoretical", "Difference", "95 % range", "In range"];
        foreach (string header in headers)
        {
            _table.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = header,
                SortMode = DataGridViewColumnSortMode.NotSortable,
                MinimumWidth = header == "95 % range" ? 150 : 72,
                FillWeight = header == "95 % range" ? 190 : 100,
                DefaultCellStyle = new DataGridViewCellStyle
                {
                    Alignment = header == "State" ? DataGridViewContentAlignment.MiddleLeft : DataGridViewContentAlignment.MiddleRight,
                    Font = header == "State" ? Theme.UiBoldFont : Theme.NumberFont,
                },
            });
        }
        _table.Columns[5].ToolTipText = "p ± 1.96·√(p(1−p)/N): where an independent sample frequency falls about 95 % of the time.";

        var split = new SplitContainer { Dock = DockStyle.Fill, BackColor = Theme.Border, SplitterWidth = 1 };
        var tableHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface };
        tableHost.Controls.Add(_table);
        split.Panel1.Controls.Add(tableHost);
        split.Panel2.Controls.Add(_chart);
        HandleCreated += (_, _) =>
        {
            split.Panel1MinSize = 300;
            split.SplitterDistance = Math.Clamp(split.Width / 2, 300, 760);
        };

        var comparisonPanel = new Panel { Dock = DockStyle.Fill };
        comparisonPanel.Controls.Add(split);
        comparisonPanel.Controls.Add(_statistics);
        comparisonPanel.Controls.Add(comparisonHeader);

        Controls.Add(comparisonPanel);
        Controls.Add(sequencePanel);
        Controls.Add(_banner);
        Controls.Add(controls);
    }

    // ================================================================== model → view

    private void OnChainChanged(object? sender, MarkovChainChangedEventArgs e)
    {
        if (e.Has(MarkovChainChangeKind.Structure | MarkovChainChangeKind.Transitions | MarkovChainChangeKind.InitialDistribution))
        {
            _chainGeneration++;
            _cancellation?.Cancel();
            _resultsStale = _result is not null || _singlePath is not null || IsRunning;
            _result = null;
            _singlePath = null;
        }
    }

    private void OnValidationChanged(object? sender, EventArgs e)
    {
        var validation = _validation.Validation;
        bool usable = validation.IsValid && _chain.StateCount > 0;
        _banner.Visible = !usable;
        _banner.Text = $"⚠  The chain is not valid ({validation.Summary}). Fix it in the Editor tab to run random simulations.";
        UpdateCommandStates();

        if (_resultsStale)
        {
            _resultsStale = false;
            ShowNotice("The chain changed, so previous results were cleared.");
        }
        ShowPath();
        ShowComparison();
    }

    private bool IsRunning => _cancellation is not null;

    private void UpdateCommandStates()
    {
        bool usable = _validation.Validation.IsValid && _chain.StateCount > 0;
        _pathButton.Enabled = _runButton.Enabled = usable && !IsRunning;
        _stepsInput.Enabled = _runsInput.Enabled = _seedInput.Enabled = !IsRunning;
        _cancelButton.Enabled = IsRunning;
        _progress.Visible = IsRunning;
    }

    // ================================================================== commands

    private bool TryReadSeed(out int? seed)
    {
        seed = null;
        string text = _seedInput.Text.Trim();
        if (text.Length == 0) return true;
        if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
        {
            seed = value;
            return true;
        }
        MessageBox.Show(this, "The seed must be a whole number, or empty for a random seed.", "Seed",
            MessageBoxButtons.OK, MessageBoxIcon.Information);
        return false;
    }

    private void GenerateSinglePath()
    {
        if (!TryReadSeed(out int? seed)) return;
        var simulation = RandomSimulation.FromChain(_chain, seed);
        _singlePath = simulation.GeneratePath((int)_stepsInput.Value);
        ShowPath();
    }

    /// <summary>
    /// Starts a background simulation. Completion and progress are marshalled back with
    /// <see cref="Control.BeginInvoke(Delegate)"/>, so correctness never depends on the ambient
    /// SynchronizationContext. Results computed for an older version of the chain are discarded.
    /// </summary>
    private void StartSimulations()
    {
        if (IsRunning || !TryReadSeed(out int? seed)) return;

        int runs = (int)_runsInput.Value, steps = (int)_stepsInput.Value;
        if ((long)runs * (steps + 1L) > RandomSimulation.MaxTotalStates)
        {
            MessageBox.Show(this,
                string.Create(CultureInfo.InvariantCulture, $"runs × (steps + 1) = {(long)runs * (steps + 1L):N0} exceeds the limit of {RandomSimulation.MaxTotalStates:N0}. Reduce the runs or steps."),
                "Simulation too large", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Snapshot of the chain, taken on the UI thread before going to the background.
        var simulation = RandomSimulation.FromChain(_chain, seed);
        var cancellation = new CancellationTokenSource();
        int generation = _chainGeneration;
        _cancellation = cancellation;
        _progress.Maximum = runs;
        _progress.Value = 0;
        UpdateCommandStates();
        ShowNotice("Simulating…");

        var progress = new UiProgress(this, cancellation);
        Task.Run(() => simulation.Run(runs, steps, progress, cancellation.Token), cancellation.Token)
            .ContinueWith(task => PostToUi(() => OnSimulationFinished(task, cancellation, generation)), TaskScheduler.Default);
    }

    private void OnSimulationFinished(Task<RandomSimulationResult> task, CancellationTokenSource cancellation, int generation)
    {
        if (ReferenceEquals(_cancellation, cancellation)) _cancellation = null;
        cancellation.Dispose();

        if (task.IsCanceled || task.Exception?.InnerException is OperationCanceledException)
        {
            if (!_resultsStale && generation == _chainGeneration) ShowNotice("Simulation cancelled.");
        }
        else if (task.IsFaulted)
        {
            ShowNotice("Simulation failed: " + task.Exception!.InnerException!.Message);
        }
        else if (generation == _chainGeneration)
        {
            _result = task.Result;
            _singlePath = _result.FirstPath;
            ShowPath();
            ShowComparison();
        }
        // else: the chain was edited while this run was in flight; its results describe an old chain.

        UpdateCommandStates();
    }

    /// <summary>Runs <paramref name="action"/> on this control's UI thread, unless the control is gone.</summary>
    private void PostToUi(Action action)
    {
        if (IsDisposed || !IsHandleCreated) return;
        try
        {
            BeginInvoke((MethodInvoker)(() => { if (!IsDisposed) action(); }));
        }
        catch (InvalidOperationException) { /* handle destroyed or control disposed between the check and the call */ }
    }

    /// <summary>Progress sink that updates the progress bar on the UI thread (only for the current run).</summary>
    private sealed class UiProgress(RandomSimulationPanel owner, CancellationTokenSource run) : IProgress<int>
    {
        public void Report(int value) => owner.PostToUi(() =>
        {
            if (ReferenceEquals(owner._cancellation, run))
                owner._progress.Value = Math.Min(value, owner._progress.Maximum);
        });
    }

    // ================================================================== rendering results

    private string StateName(int index)
        => index < _chain.StateCount ? Theme.DisplayName(_chain.States[index], index) : $"#{index + 1}";

    private void ShowPath()
    {
        if (_singlePath is null)
        {
            _sequenceTitle.Text = "Generated sequence";
            _sequence.Text = string.Empty;
            _pathSummary.Text = "Click “Generate path” to draw a random sequence of states.";
            return;
        }

        int steps = _singlePath.Length - 1;
        _sequenceTitle.Text = _result is not null && ReferenceEquals(_singlePath, _result.FirstPath)
            ? $"Generated sequence (run 1 of {_result.Runs:N0}, {steps:N0} steps)"
            : $"Generated sequence ({steps:N0} steps)";

        var text = new StringBuilder();
        int shown = Math.Min(_singlePath.Length, MaxDisplayedPathStates);
        for (int t = 0; t < shown; t++)
        {
            if (t > 0) text.Append("  →  ");
            text.Append(StateName(_singlePath[t]));
        }
        if (shown < _singlePath.Length)
            text.Append($"  →  … ({_singlePath.Length - shown:N0} more)");
        _sequence.Text = text.ToString();

        var visits = _singlePath.GroupBy(s => s).OrderBy(g => g.Key).Select(g => $"{StateName(g.Key)} ×{g.Count()}");
        _pathSummary.Text = "Visits in this path: " + string.Join("  ·  ", visits);
    }

    private void ShowComparison()
    {
        _table.Rows.Clear();
        if (_result is null)
        {
            _chart.SetData([], []);
            if (!IsRunning && _statistics.Tag is not "notice") _statistics.Text = string.Empty;
            return;
        }

        bool finalMode = _modeSelector.SelectedIndex == 0;
        var comparison = finalMode ? _result.CompareFinalStates() : _result.CompareOccupancy();
        var culture = CultureInfo.InvariantCulture;

        foreach (var row in comparison.Rows)
        {
            string range = row.AcceptanceLow is double low && row.AcceptanceHigh is double high
                ? string.Create(culture, $"{low:0.0000} – {high:0.0000}") : "n/a";
            string within = row.WithinRange switch { true => "✓ yes", false => "✗ no", null => "n/a" };

            int index = _table.Rows.Add(
                StateName(row.StateIndex),
                row.ObservedCount.ToString("N0", culture),
                row.ObservedFrequency.ToString("0.0000", culture),
                row.ExpectedProbability.ToString("0.0000", culture),
                row.Difference.ToString("+0.0000;−0.0000;0.0000", culture),
                range,
                within);

            var withinCell = _table.Rows[index].Cells[6];
            withinCell.Style.ForeColor = row.WithinRange switch { true => Theme.SuccessText, false => Theme.ErrorText, null => Theme.MutedText };
        }

        var categories = comparison.Rows.Select(r => StateName(r.StateIndex)).ToList();
        var ranges = comparison.Rows.Select(r => r.AcceptanceLow is double l && r.AcceptanceHigh is double h ? ((double, double)?)(l, h) : null).ToList();
        _chart.RangeLegend = finalMode ? "95 % range of theory" : null;
        _chart.SetData(categories,
        [
            new BarSeries("Observed", ChartPalette.Slot(0), comparison.Rows.Select(r => r.ObservedFrequency).ToList()),
            new BarSeries(finalMode ? "Theoretical π(n)" : "Theoretical mean of π(0…n)", ChartPalette.Slot(1),
                comparison.Rows.Select(r => r.ExpectedProbability).ToList(), finalMode ? ranges : null),
        ]);

        _statistics.Tag = null;
        _statistics.Text = BuildStatistics(comparison, finalMode);
    }

    private string BuildStatistics(FrequencyComparison comparison, bool finalMode)
    {
        var culture = CultureInfo.InvariantCulture;
        string sample = finalMode
            ? string.Create(culture, $"N = {comparison.Total:N0} independent runs of {_result!.Steps:N0} steps")
            : string.Create(culture, $"N = {comparison.Total:N0} visited states ({_result!.Runs:N0} runs × {_result.Steps + 1:N0} time points)");
        string line1 = string.Create(culture, $"{sample}   ·   total variation distance = {comparison.TotalVariationDistance:0.0000}");

        if (comparison.ChiSquare is not { } test)
        {
            return line1 + Environment.NewLine + (finalMode
                ? "χ² test not applicable: only one state is possible after n steps."
                : "States along a path are dependent, so binomial ranges and the χ² test do not apply here.");
        }

        string verdict = test.PValue >= 0.05
            ? "consistent with the theoretical distribution at the 5 % level"
            : "significantly different from the theoretical distribution at the 5 % level";
        string line2 = string.Create(culture, $"Pearson χ² = {test.Statistic:0.###} (df = {test.DegreesOfFreedom}), p = {test.PValue:0.####} → {verdict}");
        if (!test.IsReliable) line2 += " (approximate: some expected counts are below 5)";
        return line1 + Environment.NewLine + line2;
    }

    private void ShowNotice(string text)
    {
        _statistics.Tag = "notice";
        _statistics.Text = text;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cancellation?.Cancel();
            _chain.Changed -= OnChainChanged;
            _validation.ValidationChanged -= OnValidationChanged;
        }
        base.Dispose(disposing);
    }
}
