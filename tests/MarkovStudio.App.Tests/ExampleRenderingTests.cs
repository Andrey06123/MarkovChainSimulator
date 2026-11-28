using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.UI;
using MarkovStudio.UI.Analysis;
using MarkovStudio.UI.Graph;
using MarkovStudio.Validation;

namespace MarkovStudio.App.Tests;

/// <summary>Renders every built-in example in the graph and analysis views (offscreen) to catch layout or paint failures.</summary>
public class ExampleRenderingTests
{
    private sealed class ModelValidation(MarkovChain chain) : IChainValidationSource
    {
        public ValidationResult Validation => MarkovChainValidator.Default.Validate(chain);
        public event EventHandler? ValidationChanged { add { } remove { } }
    }

    public static IEnumerable<object[]> Examples() => ExampleChains.All.Select((e, i) => new object[] { i });

    [Theory]
    [MemberData(nameof(Examples))]
    public void Example_RendersInGraphAndAnalysis(int index)
    {
        var example = ExampleChains.All[index];
        var chain = example.Create();
        string slug = example.Title.ToLowerInvariant().Replace(' ', '-');

        RenderHelper.RenderHosted(new GraphView(chain), new Size(1100, 720), $"example-{slug}-graph.png");

        var analysis = new AnalysisView(chain, new ModelValidation(chain));
        RenderHelper.RenderHosted(analysis, new Size(1100, 720), $"example-{slug}-absorption.png", root =>
        {
            RenderHelper.Find<TabControl>(root)!.SelectedIndex = 2; // Absorption
        });
    }
}
