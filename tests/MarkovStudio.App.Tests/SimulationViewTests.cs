using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.UI;
using MarkovStudio.UI.Simulation;
using MarkovStudio.Validation;
using MarkovStudio.Visualization.Charts;

namespace MarkovStudio.App.Tests;

public class SimulationViewTests
{
    /// <summary>Validation source that simply validates the model (no editor involved).</summary>
    private sealed class ModelValidation : IChainValidationSource
    {
        private readonly MarkovChain _chain;
        public ModelValidation(MarkovChain chain) => _chain = chain;
        public ValidationResult Validation => MarkovChainValidator.Default.Validate(_chain);
        public event EventHandler? ValidationChanged;
        public void Raise() => ValidationChanged?.Invoke(this, EventArgs.Empty);
    }

    [Fact]
    public void DistributionPanel_RunsAndRenders()
    {
        var chain = ExampleChains.Weather();
        var source = new ModelValidation(chain);
        var panel = new DistributionSimulationPanel(chain, source);

        RenderHelper.RenderHosted(panel, new Size(1200, 700), "simulation-distribution.png", root =>
        {
            var run = RenderHelper.Find<Button>(root.Controls.OfType<FlowLayoutPanel>().First())!;
            var buttons = root.Controls.OfType<FlowLayoutPanel>().First().Controls.OfType<Button>().ToList();
            buttons.Single(b => b.Text == "Run steps").PerformClick();

            var grid = RenderHelper.Find<DataGridView>(root)!;
            Assert.Equal(21, grid.RowCount);                 // π(0) … π(20)
            Assert.Equal(1 + 3 + 2, grid.ColumnCount);       // n, states, Σ, Δ

            RenderHelper.Find<LineChartControl>(root)!.ShowHover(3);
        });
    }

    [Fact]
    public void DistributionPanel_DisablesWhenInvalid()
    {
        var chain = ExampleChains.Weather();
        var source = new ModelValidation(chain);
        var panel = new DistributionSimulationPanel(chain, source);

        RenderHelper.RenderHosted(panel, new Size(1000, 600), "simulation-invalid.png", root =>
        {
            chain.SetTransitionProbability(0, 0, 0.2);
            source.Raise();
            var buttons = root.Controls.OfType<FlowLayoutPanel>().First().Controls.OfType<Button>().ToList();
            Assert.All(buttons, b => Assert.False(b.Enabled));
            Assert.Equal(0, RenderHelper.Find<DataGridView>(root)!.RowCount);
        });
    }

    [Fact]
    public void RandomPanel_RunsSimulationAndRendersComparison()
    {
        var chain = ExampleChains.Weather();
        var source = new ModelValidation(chain);
        var panel = new RandomSimulationPanel(chain, source);

        RenderHelper.RenderHosted(panel, new Size(1280, 800), "simulation-random.png", root =>
        {
            var toolbar = root.Controls.OfType<FlowLayoutPanel>().First();
            toolbar.Controls.OfType<TextBox>().Single().Text = "2024"; // reproducible
            toolbar.Controls.OfType<Button>().Single(b => b.Text == "Run simulations").PerformClick();

            // The simulation runs on a background task; pump messages until results arrive.
            var grid = RenderHelper.Find<DataGridView>(root)!;
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (grid.RowCount == 0 && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            for (int i = 0; i < 20; i++) { Application.DoEvents(); Thread.Sleep(5); }

            Assert.Equal(3, grid.RowCount);
            Assert.Contains("→", RenderHelper.Find<TextBox>(root.Controls.OfType<Panel>().First(p => p.Height == 138))!.Text);
            var statistics = root.Controls.OfType<Panel>().SelectMany(p => p.Controls.OfType<Label>()).Select(l => l.Text).ToList();
            Assert.Contains(statistics, text => text.Contains("χ²"));
            Assert.True(toolbar.Controls.OfType<Button>().Single(b => b.Text == "Run simulations").Enabled, "Run button should be re-enabled");
            RenderHelper.Find<BarChartControl>(root)!.ShowHover(1);
        });
    }

    [Fact]
    public void RandomPanel_DiscardsResultsWhenChainChangesDuringRun()
    {
        var chain = ExampleChains.Weather();
        var source = new ModelValidation(chain);
        var panel = new RandomSimulationPanel(chain, source);

        RenderHelper.RenderHosted(panel, new Size(1100, 700), "simulation-random-cancelled.png", root =>
        {
            var toolbar = root.Controls.OfType<FlowLayoutPanel>().First();
            toolbar.Controls.OfType<NumericUpDown>().ElementAt(1).Value = 1_000_000; // runs: long enough to still be running
            var run = toolbar.Controls.OfType<Button>().Single(b => b.Text == "Run simulations");
            run.PerformClick();
            Assert.False(run.Enabled);

            // Edit the chain mid-run (the row still sums to 1).
            chain.BeginUpdate();
            chain.SetTransitionProbability(0, 0, 0.6);
            chain.SetTransitionProbability(0, 1, 0.3);
            chain.EndUpdate();
            source.Raise();

            var deadline = DateTime.UtcNow.AddSeconds(30);
            while (!run.Enabled && DateTime.UtcNow < deadline)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }

            Assert.True(run.Enabled, "The panel should recover after the cancelled run.");
            Assert.Equal(0, RenderHelper.Find<DataGridView>(root)!.RowCount);
        });
    }

    [Fact]
    public void StateSeries_FoldsExtraStatesIntoOther()
    {
        var names = Enumerable.Range(1, 12).Select(i => $"S{i}").ToList();
        var series = StateSeries.Assign(names, i => i == 11 ? 1.0 : 0.1 * (i % 3));

        Assert.Equal(ChartPalette.MaxSeries, series.Count);
        Assert.Contains(series, s => s.Name == "S12");              // most important kept
        Assert.StartsWith("Other", series[^1].Name);
        Assert.Equal(12, series.Sum(s => s.StateIndices.Length));   // every state counted once
        Assert.Equal(series.Count, series.Select(s => s.Color).Distinct().Count());
    }

    [Fact]
    public void StateSeries_FewStatesKeepFixedColours()
    {
        var series = StateSeries.Assign(["A", "B", "C"], _ => 0);
        Assert.Equal(new[] { ChartPalette.Slot(0), ChartPalette.Slot(1), ChartPalette.Slot(2) }, series.Select(s => s.Color));
    }

    [Theory]
    [InlineData(20, 8, new[] { 0, 5, 10, 15, 20 })]
    [InlineData(7, 10, new[] { 0, 1, 2, 3, 4, 5, 6, 7 })]
    [InlineData(1000, 5, new[] { 0, 200, 400, 600, 800, 1000 })]
    [InlineData(0, 5, new[] { 0 })]
    public void IntegerTicks_AreEvenlySpaced(int last, int target, int[] expected)
        => Assert.Equal(expected, ChartMath.IntegerTicks(last, target));

    [Theory]
    [InlineData(0, 1, new[] { 0, 0.2, 0.4, 0.6, 0.8, 1 })]
    [InlineData(0, 0.37, new[] { 0, 0.1, 0.2, 0.3 })]
    public void NiceTicks(double min, double max, double[] expected)
        => Assert.Equal(expected, ChartMath.NiceTicks(min, max, 5));
}
