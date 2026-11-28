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
