using MarkovStudio.Analysis;

namespace MarkovStudio.UI.Analysis;

/// <summary>
/// Transition matrix powers Pⁿ and the probability of being in / having visited a state after n steps.
/// </summary>
internal sealed class NStepPanel : UserControl, IAnalysisPanel
{
    private const string FromInitial = "Initial distribution π(0)";

    private readonly NumericUpDown _steps = new() { Minimum = 0, Maximum = 1_000_000, Value = 5, Width = 90, TextAlign = HorizontalAlignment.Right };
    private readonly ComboBox _start = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 210 };
    private readonly ComboBox _target = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly WrappingLabel _explanation = new();
    private readonly Label _caption = AnalysisUi.CreateCaption("Pⁿ");
    private readonly DataGridView _grid = AnalysisUi.CreateGrid(rowHeaders: true);

    private MarkovChainAnalyzer? _analyzer;
    private bool _updatingInputs;

    public NStepPanel()
    {
        BackColor = Theme.Background;

        var controls = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 44, Padding = new Padding(10, 8, 10, 4), BackColor = Theme.Surface, WrapContents = false };
        void Add(string label, Control input)
        {
            controls.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 4, 0), ForeColor = Theme.MutedText });
            input.Margin = new Padding(0, 3, 16, 0);
            controls.Controls.Add(input);
        }
        Add("Steps n:", _steps);
        Add("Start:", _start);
        Add("Target state:", _target);

        var gridHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 10) };
        gridHost.Controls.Add(_grid);

        Controls.Add(gridHost);
        Controls.Add(_caption);
        Controls.Add(_explanation);
        Controls.Add(controls);

        _steps.ValueChanged += (_, _) => Recompute();
        _start.SelectedIndexChanged += (_, _) => { if (!_updatingInputs) Recompute(); };
        _target.SelectedIndexChanged += (_, _) => { if (!_updatingInputs) Recompute(); };
    }

    public void ShowAnalysis(MarkovChainAnalyzer? analyzer)
    {
        _analyzer = analyzer;
        _updatingInputs = true;
        int start = _start.SelectedIndex, target = _target.SelectedIndex;
        _start.Items.Clear();
        _target.Items.Clear();
        if (analyzer is not null)
        {
            _start.Items.Add(FromInitial);
            foreach (string name in analyzer.StateNames)
            {
                _start.Items.Add(name);
                _target.Items.Add(name);
            }
            _start.SelectedIndex = start >= 0 && start < _start.Items.Count ? start : 0;
            _target.SelectedIndex = target >= 0 && target < _target.Items.Count ? target : analyzer.StateCount - 1;
        }
        _updatingInputs = false;
        Enabled = analyzer is not null;
        Recompute();
    }

    private void Recompute()
    {
        if (_analyzer is null || _target.SelectedIndex < 0 || _start.SelectedIndex < 0)
        {
            _explanation.Text = string.Empty;
            _grid.Columns.Clear();
            return;
        }

        var names = _analyzer.StateNames;
        int n = (int)_steps.Value;
        int target = _target.SelectedIndex;
        int start = _start.SelectedIndex - 1; // −1 = from π(0)

        var nStep = _analyzer.NStep(n);
        var visit = _analyzer.ProbabilityOfVisitWithin(n, target);
        string targetName = names[target];
        string nText = n.ToString("N0", System.Globalization.CultureInfo.InvariantCulture);

        string lines;
        if (start < 0)
        {
            double atStep = nStep.Distribution[target];
            double visited = Enumerable.Range(0, _analyzer.StateCount).Sum(i => _analyzer.Initial[i] * visit[i]);
            lines =
                $"P(Xₙ = {targetName}) = Σᵢ π₀(i)·Pⁿ(i, {targetName}) = {AnalysisUi.Number(atStep)}   (n = {nText})\n" +
                $"P({targetName} is visited at least once during steps 0…n) = {AnalysisUi.Number(visited)}\n" +
                $"π(n) = π(0)·Pⁿ = ({string.Join(", ", nStep.Distribution.Select(p => AnalysisUi.Number(p, "0.####")))})";
        }
        else
        {
            string startName = names[start];
            lines =
                $"P(Xₙ = {targetName} | X₀ = {startName}) = Pⁿ({startName}, {targetName}) = {AnalysisUi.Number(nStep.Power[start, target])}   (n = {nText})\n" +
                $"P({targetName} is visited at least once during steps 0…n | X₀ = {startName}) = {AnalysisUi.Number(visit[start])}";
        }
        _explanation.Text = lines +
            "\nThe visit probability is computed by making the target absorbing: once reached, the event has happened.";

        _caption.Text = $"P{AnalysisUi.Superscript(n)} — row = start state, column = state after n steps (darker = more likely)";
        AnalysisUi.FillMatrix(_grid, names, names, (r, c) => nStep.Power[r, c], heatmap: true);

        if (start >= 0 && _grid.RowCount > start)
        {
            _grid.ClearSelection();
            _grid.CurrentCell = _grid[target, start];
        }
    }
}
