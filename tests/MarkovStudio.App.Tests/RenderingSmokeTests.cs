using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.UI.Graph;
using MarkovStudio.Visualization;

namespace MarkovStudio.App.Tests;

/// <summary>
/// Renders the graph control offscreen (no window is shown, no input is simulated) to make sure
/// painting never throws. Set the MARKOV_RENDER_DIR environment variable to also save the
/// images as PNG files for visual inspection.
/// </summary>
public class RenderingSmokeTests
{
    [Fact]
    public void GraphControl_RendersWeatherChain_WithAndWithoutSelection()
    {
        var chain = ExampleChains.Weather();
        using var control = new MarkovGraphControl { Size = new Size(900, 620) };
        control.Graph = GraphBuilder.Build(chain);
        control.ZoomToFit();

        Render(control, "graph-weather.png");

        control.SelectState(chain.States[0].Id);
        Assert.Equal("Sunny", control.SelectedNode?.Label);
        Render(control, "graph-weather-selected.png");
    }

    [Fact]
    public void GraphControl_RendersEdgeCases()
    {
        // Absorbing state, one-way edges, long name, empty name, invalid values, single node.
        var chain = MarkovChain.Create("edge cases",
            ["Start", "A rather long state name", "", "Done"],
            new double[,]
            {
                { 0.1, 0.6, 0.3, 0 },
                { 0, 0.5, 0, 0.5 },
                { 0, 0, 1.4, double.NaN },
                { 0, 0, 0, 1 },
            }, [1, 0, 0, 0]);

        using var control = new MarkovGraphControl { Size = new Size(800, 600) };
        control.Graph = GraphBuilder.Build(chain);
        control.ZoomToFit();
        Render(control, "graph-edge-cases.png");

        control.Graph = GraphBuilder.Build(MarkovChain.Create("one", ["Only"], new double[,] { { 1 } }));
        Render(control, "graph-single.png");

        control.Graph = MarkovGraph.Empty;
        Render(control, "graph-empty.png");
    }

    [Fact]
    public void GraphView_RendersWithSidePanel()
    {
        var chain = ExampleChains.Weather();
        using var form = new OffscreenForm { Size = new Size(1200, 760) };
        var view = new GraphView(chain) { Dock = DockStyle.Fill };
        form.Controls.Add(view);
        form.Show(); // far off-screen and never activated: cannot take keyboard focus
        Application.DoEvents();

        var control = FindControl<MarkovGraphControl>(view)!;
        control.SelectState(chain.States[1].Id);
        Application.DoEvents();
        Render(form, "graph-view.png");
        form.Close();
    }

    /// <summary>A form that is shown outside the visible desktop without activation, so tests never steal focus.</summary>
    private sealed class OffscreenForm : Form
    {
        public OffscreenForm()
        {
            StartPosition = FormStartPosition.Manual;
            Location = new Point(-10000, -10000);
            ShowInTaskbar = false;
            FormBorderStyle = FormBorderStyle.None;
        }

        protected override bool ShowWithoutActivation => true;
    }

    private static T? FindControl<T>(Control root) where T : Control
        => root.Controls.OfType<T>().FirstOrDefault()
           ?? root.Controls.Cast<Control>().Select(FindControl<T>).FirstOrDefault(c => c is not null);

    private static void Render(Control control, string fileName)
    {
        using var bitmap = new Bitmap(control.Width, control.Height);
        control.DrawToBitmap(bitmap, new Rectangle(Point.Empty, control.Size));

        string? directory = Environment.GetEnvironmentVariable("MARKOV_RENDER_DIR");
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
            bitmap.Save(Path.Combine(directory, fileName));
        }
    }
}
