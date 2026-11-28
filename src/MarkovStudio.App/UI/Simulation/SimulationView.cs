using MarkovStudio.Models;

namespace MarkovStudio.UI.Simulation;

/// <summary>
/// The "Simulation" workspace with one sub-tab per kind of simulation.
/// </summary>
internal sealed class SimulationView : UserControl
{
    public SimulationView(MarkovChain chain, IChainValidationSource validation)
    {
        BackColor = Theme.Background;

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };

        var distributionPage = new TabPage("Distribution π(n)") { BackColor = Theme.Background };
        distributionPage.Controls.Add(new DistributionSimulationPanel(chain, validation) { Dock = DockStyle.Fill });
        tabs.TabPages.Add(distributionPage);

        var randomPage = new TabPage("Random simulation") { BackColor = Theme.Background };
        randomPage.Controls.Add(new RandomSimulationPanel(chain, validation) { Dock = DockStyle.Fill });
        tabs.TabPages.Add(randomPage);

        Controls.Add(tabs);
    }
}
