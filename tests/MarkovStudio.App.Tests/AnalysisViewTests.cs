using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.UI;
using MarkovStudio.UI.Analysis;
using MarkovStudio.Validation;

namespace MarkovStudio.App.Tests;

public class AnalysisViewTests
{
    private sealed class ModelValidation(MarkovChain chain) : IChainValidationSource
    {
        public ValidationResult Validation => MarkovChainValidator.Default.Validate(chain);
        public event EventHandler? ValidationChanged;
        public void Raise() => ValidationChanged?.Invoke(this, EventArgs.Empty);
    }

    private static MarkovChain GamblersRuin() => MarkovChain.Create("Gambler's ruin", ["Broke", "1", "2", "3", "Goal"], new double[,]
    {
        { 1, 0, 0, 0, 0 },
        { 0.5, 0, 0.5, 0, 0 },
        { 0, 0.5, 0, 0.5, 0 },
        { 0, 0, 0.5, 0, 0.5 },
        { 0, 0, 0, 0, 1 },
    }, [0, 0, 1, 0, 0]);

    [Theory]
    [InlineData("weather")]
    [InlineData("ruin")]
    public void AllTabsRender(string which)
    {
        var chain = which == "weather" ? ExampleChains.Weather() : GamblersRuin();
        var view = new AnalysisView(chain, new ModelValidation(chain));

        RenderHelper.RenderHosted(view, new Size(1200, 760), $"analysis-{which}-0.png", root =>
        {
            var tabs = RenderHelper.Find<TabControl>(root)!;
            for (int i = 1; i < tabs.TabCount; i++)
            {
                tabs.SelectedIndex = i;
                Application.DoEvents();
                RenderHelper.Render(root.FindForm()!, $"analysis-{which}-{i}.png");
            }
            tabs.SelectedIndex = 0;
        });
    }

    [Fact]
    public void InvalidChain_ShowsBannerAndClearsPanels()
    {
        var chain = ExampleChains.Weather();
        var source = new ModelValidation(chain);
        var view = new AnalysisView(chain, source);

        RenderHelper.RenderHosted(view, new Size(900, 600), "analysis-invalid.png", root =>
        {
            chain.SetTransitionProbability(0, 0, 0.1);
            source.Raise();
            Assert.Contains(root.Controls.OfType<Label>(), l => l.Visible && l.Text.Contains("not valid"));
        });
    }
}
