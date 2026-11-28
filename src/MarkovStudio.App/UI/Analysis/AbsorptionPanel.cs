using MarkovStudio.Analysis;

namespace MarkovStudio.UI.Analysis;

/// <summary>
/// Absorption analysis: probabilities of ending in each recurrent class, expected time to absorption
/// and the fundamental matrix N = (I − Q)⁻¹.
/// </summary>
internal sealed class AbsorptionPanel : UserControl, IAnalysisPanel
{
    private readonly WrappingLabel _explanation = new();
    private readonly DataGridView _absorptionGrid = AnalysisUi.CreateGrid(rowHeaders: true);
    private readonly DataGridView _fundamentalGrid = AnalysisUi.CreateGrid(rowHeaders: true);
    private readonly SplitContainer _split = new() { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, BackColor = Theme.Border, SplitterWidth = 1 };

    public AbsorptionPanel()
    {
        BackColor = Theme.Background;

        var absorptionHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 6) };
        absorptionHost.Controls.Add(_absorptionGrid);
        absorptionHost.Controls.Add(AnalysisUi.CreateCaption("Absorption probabilities B = N·R and expected steps t = N·1 (rows: transient start states)"));

        var fundamentalHost = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 0, 10, 10) };
        fundamentalHost.Controls.Add(_fundamentalGrid);
        fundamentalHost.Controls.Add(AnalysisUi.CreateCaption("Fundamental matrix N = (I − Q)⁻¹: expected number of visits to each transient state before absorption"));

        _split.Panel1.Controls.Add(absorptionHost);
        _split.Panel2.Controls.Add(fundamentalHost);
        HandleCreated += (_, _) => _split.SplitterDistance = Math.Clamp(_split.Height / 2, 100, Math.Max(100, _split.Height - 100));

        Controls.Add(_split);
        Controls.Add(_explanation);
    }

    public void ShowAnalysis(MarkovChainAnalyzer? analyzer)
    {
        _absorptionGrid.Columns.Clear();
        _fundamentalGrid.Columns.Clear();
        if (analyzer is null)
        {
            _explanation.Text = string.Empty;
            return;
        }

        var names = analyzer.StateNames;
        AbsorptionResult result;
        try
        {
            result = analyzer.Absorption;
        }
        catch (InvalidOperationException ex)
        {
            _explanation.Text = "The absorption analysis cannot be calculated: " + ex.Message;
            _split.Visible = false;
            return;
        }

        if (!result.HasTransientStates)
        {
            _split.Visible = false;
            _explanation.Text =
                "Every state is recurrent, so there is nothing to be absorbed from: wherever the chain starts it is already in a " +
                "closed class and stays there. (Absorption analysis applies to chains with transient states, e.g. chains with absorbing states.)";
            return;
        }

        _split.Visible = true;
        var transientNames = result.TransientStates.Select(s => names[s]).ToList();
        var classLabels = result.RecurrentClasses.Select(c => AnalysisUi.ClassLabel(c, names)).ToList();

        // Absorption probabilities + expected steps + standard deviation
        var columns = classLabels.Select(l => $"→ {l}").Concat(["E[steps]", "SD[steps]"]).ToList();
        AnalysisUi.FillMatrix(_absorptionGrid, transientNames, columns, (r, c) =>
            c < classLabels.Count ? result.AbsorptionProbabilities[r, c]
            : c == classLabels.Count ? result.ExpectedStepsToAbsorption[r]
            : Math.Sqrt(result.VarianceOfSteps[r]), heatmap: false);
        for (int r = 0; r < transientNames.Count; r++)
            for (int c = 0; c < classLabels.Count; c++)
                ShadeProbability(_absorptionGrid[c, r], result.AbsorptionProbabilities[r, c]);

        double maxVisits = 0;
        foreach (double v in result.FundamentalMatrix) maxVisits = Math.Max(maxVisits, v);
        AnalysisUi.FillMatrix(_fundamentalGrid, transientNames, transientNames, (r, c) => result.FundamentalMatrix[r, c], heatmap: true, heatMax: maxVisits);

        var absorbing = analyzer.Classification.AbsorbingStates.Select(s => names[s]).ToList();
        _explanation.Text =
            $"Transient states: {string.Join(", ", transientNames)}. Recurrent classes the chain can end in: {string.Join("; ", classLabels)}" +
            (absorbing.Count > 0 ? $" (absorbing states: {string.Join(", ", absorbing)})" : "") + ".\n" +
            "With Q = P restricted to the transient states and R the transitions from them into recurrent states, " +
            "N = (I − Q)⁻¹ = I + Q + Q² + … counts expected visits, B = N·R gives the probability of being absorbed into each class " +
            "(each row sums to 1), and t = N·1 is the expected number of steps before absorption.";
    }

    private static void ShadeProbability(DataGridViewCell cell, double p)
    {
        if (p > 0.999999) cell.Style.ForeColor = Theme.SuccessText;
        else if (p < 1e-12) cell.Style.ForeColor = Theme.ZeroText;
    }
}
