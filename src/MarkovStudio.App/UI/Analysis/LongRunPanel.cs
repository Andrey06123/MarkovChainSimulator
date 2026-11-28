using System.Globalization;
using System.Text;
using MarkovStudio.Analysis;
using MarkovStudio.Visualization.Charts;

namespace MarkovStudio.UI.Analysis;

/// <summary>
/// Long-run behaviour: communicating classes (transient / recurrent / absorbing, period) and the
/// stationary distribution(s), with an explanation of what the structure implies.
/// </summary>
internal sealed class LongRunPanel : UserControl, IAnalysisPanel
{
    private readonly WrappingLabel _explanation = new();
    private readonly DataGridView _stationaryGrid = AnalysisUi.CreateGrid(rowHeaders: false);
    private readonly DataGridView _classGrid = AnalysisUi.CreateGrid(rowHeaders: false);
    private readonly BarChartControl _chart = new() { Dock = DockStyle.Fill, YAxisTitle = "Probability", EmptyMessage = "" };

    public LongRunPanel()
    {
        BackColor = Theme.Background;

        var top = new SplitContainer { Dock = DockStyle.Fill, BackColor = Theme.Border, SplitterWidth = 1 };
        var stationaryHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Background, Padding = new Padding(10, 0, 4, 6) };
        stationaryHost.Controls.Add(_stationaryGrid);
        stationaryHost.Controls.Add(AnalysisUi.CreateCaption("Stationary distribution  (π = πP, Σπ = 1)"));
        top.Panel1.Controls.Add(stationaryHost);
        top.Panel2.Controls.Add(_chart);

        var classHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 10) };
        classHost.Controls.Add(_classGrid);
        classHost.Controls.Add(AnalysisUi.CreateCaption("Communicating classes"));

        var vertical = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Theme.Border, SplitterWidth = 1 };
        vertical.Panel1.Controls.Add(top);
        vertical.Panel2.Controls.Add(classHost);
        HandleCreated += (_, _) =>
        {
            top.SplitterDistance = Math.Clamp(top.Width / 2, 200, Math.Max(200, top.Width - 200));
            vertical.SplitterDistance = Math.Clamp(vertical.Height * 3 / 5, 120, Math.Max(120, vertical.Height - 120));
        };

        Controls.Add(vertical);
        Controls.Add(_explanation);
    }

    public void ShowAnalysis(MarkovChainAnalyzer? analyzer)
    {
        if (analyzer is null)
        {
            _explanation.Text = string.Empty;
            _stationaryGrid.Columns.Clear();
            _classGrid.Columns.Clear();
            _chart.SetData([], []);
            return;
        }

        var names = analyzer.StateNames;
        var classification = analyzer.Classification;
        var stationary = analyzer.Stationary;

        FillStationary(names, stationary);
        FillClasses(names, classification, stationary);
        _explanation.Text = Explain(analyzer);
    }

    private void FillStationary(IReadOnlyList<string> names, StationaryResult stationary)
    {
        var headers = new List<string> { "State" };
        if (stationary.IsUnique)
        {
            headers.Add("π");
            headers.Add("Mean return time 1/π");
        }
        else
        {
            headers.AddRange(stationary.PerClass.Select(c => $"π on {AnalysisUi.ClassLabel(c.Class, names)}"));
        }
        if (stationary.LimitFromInitial is not null)
            headers.Add("lim π(n) from π(0)");

        AnalysisUi.SetColumns(_stationaryGrid, headers, firstIsText: true);
        for (int i = 0; i < names.Count; i++)
        {
            var row = new List<string> { names[i] };
            if (stationary.IsUnique)
            {
                double p = stationary.Unique![i];
                row.Add(AnalysisUi.Number(p));
                row.Add(p > 1e-15 ? AnalysisUi.Number(1 / p, "0.####") : "∞ (transient)");
            }
            else
            {
                row.AddRange(stationary.PerClass.Select(c => c.Distribution is null ? "—" : AnalysisUi.Number(c.Distribution[i])));
            }
            if (stationary.LimitFromInitial is not null)
                row.Add(AnalysisUi.Number(stationary.LimitFromInitial[i]));
            _stationaryGrid.Rows.Add(row.ToArray());
        }

        // Chart: the unique π, otherwise the limit reached from π(0) (if any).
        var values = stationary.Unique ?? stationary.LimitFromInitial;
        if (values is null)
        {
            _chart.EmptyMessage = "No single long-run distribution to plot: the limit depends on the start and π(n) did not converge.";
            _chart.SetData([], []);
        }
        else
        {
            string label = stationary.IsUnique ? "Stationary π" : "lim π(n) from π(0)";
            _chart.SetData(names, [new BarSeries(label, ChartPalette.Slot(0), values.ToArray())]);
        }
    }

    private void FillClasses(IReadOnlyList<string> names, StateClassification classification, StationaryResult stationary)
    {
        AnalysisUi.SetColumns(_classGrid, ["Class", "States", "Type", "Period", "Meaning"], firstIsText: true);
        _classGrid.Columns[1].FillWeight = 160;
        _classGrid.Columns[4].FillWeight = 260;
        foreach (int col in new[] { 1, 2, 3, 4 })
        {
            _classGrid.Columns[col].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            _classGrid.Columns[col].DefaultCellStyle.Font = Theme.UiFont;
        }
        _classGrid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

        foreach (var c in classification.Classes)
        {
            string type = c.IsAbsorbing ? "Absorbing" : c.IsRecurrent ? "Recurrent (closed)" : "Transient";
            string period = c.Period switch { 0 => "—", 1 => "1 (aperiodic)", _ => c.Period.ToString(CultureInfo.InvariantCulture) };
            string meaning = c.IsAbsorbing
                ? "Once entered, the chain stays here forever."
                : c.IsRecurrent
                    ? c.Period > 1
                        ? $"Never left once entered; states are revisited in a cycle of length {c.Period}."
                        : "Never left once entered; every state in it is revisited infinitely often."
                    : c.Period == 0
                        ? "Can be visited at most once and is then left for good."
                        : "Visited only finitely often: eventually the chain leaves it forever.";

            int row = _classGrid.Rows.Add($"C{c.Id + 1}", string.Join(", ", c.States.Select(s => names[s])), type, period, meaning);
            _classGrid.Rows[row].Cells[2].Style.ForeColor = c.IsTransient ? Theme.WarningText : Theme.SuccessText;
        }
    }

    private static string Explain(MarkovChainAnalyzer analyzer)
    {
        var classification = analyzer.Classification;
        var stationary = analyzer.Stationary;
        var names = analyzer.StateNames;
        var recurrent = classification.RecurrentClasses.ToList();
        var text = new StringBuilder();
        var culture = CultureInfo.InvariantCulture;

        // Structure
        if (classification.IsIrreducible)
            text.Append("The chain is irreducible: every state can reach every other state. ");
        else
            text.Append($"The chain has {classification.Classes.Count} communicating classes: {recurrent.Count} recurrent and " +
                        $"{classification.Classes.Count - recurrent.Count} transient. ");
        if (classification.AbsorbingStates.Count > 0)
            text.Append($"Absorbing states: {string.Join(", ", classification.AbsorbingStates.Select(s => names[s]))}. ");
        if (classification.TransientStates.Count > 0)
            text.Append($"Transient states ({string.Join(", ", classification.TransientStates.Select(s => names[s]))}) are eventually left forever, so they get probability 0 in the long run. ");
        text.AppendLine();

        // Stationary distribution
        if (stationary.IsUnique)
        {
            var single = recurrent[0];
            text.Append("There is exactly one recurrent class, so the stationary distribution is unique. ");
            text.Append(single.Period == 1
                ? "That class is aperiodic, so π(n) → π from every starting distribution, and π(i) is also the long-run fraction of time spent in state i. "
                : $"That class has period {single.Period}, so π(n) can oscillate and need not converge; π is still the long-run fraction of time spent in each state. ");
            text.Append("For recurrent states the mean return time equals 1/π(i) (Kac's formula).");
        }
        else
        {
            text.Append($"There are {recurrent.Count} recurrent classes, so the stationary distribution is not unique: each class has its own, " +
                        "and every weighted mixture of them is stationary too. The long-run behaviour depends on where the chain starts " +
                        "(see the Absorption tab for which class is reached).");
        }
        text.AppendLine();

        // Numerical checks
        double residual = stationary.PerClass.Select(c => c.Residual).DefaultIfEmpty(0).Max();
        text.Append(string.Create(culture, $"Check: max |πP − π| = {residual:0.0E+0}. "));
        text.Append(stationary.IterationConverged
            ? string.Create(culture, $"Iterating π(n+1) = π(n)P from your π(0) converged after {stationary.IterationsUsed:N0} steps (change ≤ 1e-13).")
            : string.Create(culture, $"Iterating π(n+1) = π(n)P from your π(0) did not converge within {stationary.IterationsUsed:N0} steps — expected for a periodic chain."));
        return text.ToString();
    }
}
