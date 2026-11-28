using System.Globalization;
using MarkovStudio.Analysis;

namespace MarkovStudio.UI.Analysis;

/// <summary>
/// Expected hitting times: for a chosen target set A, the probability of ever reaching A and the
/// expected number of steps to do so from every state, plus return statistics for a single target.
/// </summary>
internal sealed class HittingTimesPanel : UserControl, IAnalysisPanel
{
    private readonly CheckedListBox _targets = new() { Dock = DockStyle.Fill, CheckOnClick = true, BorderStyle = BorderStyle.None, IntegralHeight = false };
    private readonly WrappingLabel _explanation = new();
    private readonly DataGridView _grid = AnalysisUi.CreateGrid(rowHeaders: false);

    private MarkovChainAnalyzer? _analyzer;
    private bool _updatingTargets;

    public HittingTimesPanel()
    {
        BackColor = Theme.Background;

        var targetPanel = new Panel { Dock = DockStyle.Left, Width = 220, Padding = new Padding(10, 0, 6, 10), BackColor = Theme.Background };
        var listHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Surface, Padding = new Padding(4) };
        listHost.Controls.Add(_targets);
        targetPanel.Controls.Add(listHost);
        targetPanel.Controls.Add(AnalysisUi.CreateCaption("Target state(s) A"));

        var resultPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(4, 0, 10, 10) };
        resultPanel.Controls.Add(_grid);
        resultPanel.Controls.Add(AnalysisUi.CreateCaption("From each start state"));

        Controls.Add(resultPanel);
        Controls.Add(targetPanel);
        Controls.Add(_explanation);

        // ItemCheck fires before the check state changes, so recompute afterwards.
        _targets.ItemCheck += (_, _) => { if (!_updatingTargets) BeginInvoke((MethodInvoker)Recompute); };
    }

    public void ShowAnalysis(MarkovChainAnalyzer? analyzer)
    {
        _analyzer = analyzer;
        var previouslyChecked = _targets.CheckedIndices.Cast<int>().ToHashSet();
        bool sameStates = analyzer is not null && _targets.Items.Count == analyzer.StateCount;

        _updatingTargets = true;
        _targets.Items.Clear();
        if (analyzer is not null)
        {
            for (int i = 0; i < analyzer.StateCount; i++)
                _targets.Items.Add(analyzer.StateNames[i], sameStates ? previouslyChecked.Contains(i) : i == analyzer.StateCount - 1);
            if (_targets.CheckedIndices.Count == 0) _targets.SetItemChecked(analyzer.StateCount - 1, true);
        }
        _updatingTargets = false;
        Enabled = analyzer is not null;
        Recompute();
    }

    private void Recompute()
    {
        _grid.Columns.Clear();
        if (_analyzer is null)
        {
            _explanation.Text = string.Empty;
            return;
        }

        var targets = _targets.CheckedIndices.Cast<int>().ToList();
        if (targets.Count == 0)
        {
            _explanation.Text = "Tick at least one target state.";
            return;
        }

        var names = _analyzer.StateNames;
        HittingTimeResult result;
        try
        {
            result = _analyzer.HittingTimes(targets);
        }
        catch (InvalidOperationException ex)
        {
            _explanation.Text = "Hitting times cannot be calculated: " + ex.Message;
            return;
        }

        string targetText = targets.Count == 1 ? names[targets[0]] : "{" + string.Join(", ", targets.Select(t => names[t])) + "}";
        AnalysisUi.SetColumns(_grid, ["Start state", $"P(ever reach {targetText})", $"E[steps to reach {targetText}]"], firstIsText: true);
        for (int i = 0; i < names.Count; i++)
        {
            int row = _grid.Rows.Add(names[i], AnalysisUi.Number(result.HitProbability[i]), AnalysisUi.Number(result.ExpectedSteps[i], "0.####"));
            if (double.IsPositiveInfinity(result.ExpectedSteps[i]))
                _grid.Rows[row].Cells[2].Style.ForeColor = Theme.WarningText;
            if (result.Targets.Contains(i))
                _grid.Rows[row].DefaultCellStyle.BackColor = Theme.SelectionBack;
        }

        string text =
            $"h(i) = P(reach {targetText} from i) solves h = 1 on the target and h(i) = Σⱼ P(i,j)·h(j) elsewhere; states that cannot reach the target get 0. " +
            $"The expected time k(i) solves k = 0 on the target and k(i) = 1 + Σⱼ P(i,j)·k(j); it is finite only where h(i) = 1 (∞ means the target may never be reached).";

        if (result.ReturnProbability is double returnProbability && result.MeanReturnTime is double meanReturn)
        {
            string name = names[targets[0]];
            var culture = CultureInfo.InvariantCulture;
            text += "\n" + (returnProbability >= 1 - HittingTimeCalculator.CertaintyTolerance
                ? string.Create(culture, $"Starting from {name}, the chain returns to {name} with probability 1 (recurrent); mean return time = {meanReturn:0.####} steps.")
                : string.Create(culture, $"Starting from {name}, the chain returns to {name} only with probability {returnProbability:0.####} < 1, so {name} is transient (mean return time ∞)."));
            if (_analyzer.Stationary.Unique is { } pi && pi[targets[0]] > 0)
                text += string.Create(culture, $" Kac's formula check: 1/π({name}) = {1 / pi[targets[0]]:0.####}.");
        }
        _explanation.Text = text;
    }
}
