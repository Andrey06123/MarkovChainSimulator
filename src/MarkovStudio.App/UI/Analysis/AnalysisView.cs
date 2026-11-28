using MarkovStudio.Analysis;
using MarkovStudio.Models;

namespace MarkovStudio.UI.Analysis;

/// <summary>
/// The "Analysis" workspace. Creates one <see cref="MarkovChainAnalyzer"/> per valid version of the
/// chain and hands it to every sub-panel (n-step, long-run, absorption, hitting times).
/// </summary>
internal sealed class AnalysisView : UserControl
{
    private readonly MarkovChain _chain;
    private readonly IChainValidationSource _validation;
    private readonly IAnalysisPanel[] _panels;
    private readonly Label _banner = Simulation.DistributionSimulationPanel.CreateBanner();

    private MarkovChainAnalyzer? _analyzer;
    private bool _chainChanged = true;

    public AnalysisView(MarkovChain chain, IChainValidationSource validation)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
        _validation = validation ?? throw new ArgumentNullException(nameof(validation));
        BackColor = Theme.Background;

        var nStep = new NStepPanel { Dock = DockStyle.Fill };
        var longRun = new LongRunPanel { Dock = DockStyle.Fill };
        var absorption = new AbsorptionPanel { Dock = DockStyle.Fill };
        var hitting = new HittingTimesPanel { Dock = DockStyle.Fill };
        _panels = [nStep, longRun, absorption, hitting];

        var tabs = new TabControl { Dock = DockStyle.Fill, Padding = new Point(12, 4) };
        AddPage(tabs, "n-step probabilities", nStep);
        AddPage(tabs, "Stationary & classes", longRun);
        AddPage(tabs, "Absorption", absorption);
        AddPage(tabs, "Hitting times", hitting);

        Controls.Add(tabs);
        Controls.Add(_banner);

        _chain.Changed += OnChainChanged;
        _validation.ValidationChanged += OnValidationChanged;
        OnValidationChanged(this, EventArgs.Empty);
    }

    private static void AddPage(TabControl tabs, string title, Control content)
    {
        var page = new TabPage(title) { BackColor = Theme.Background };
        page.Controls.Add(content);
        tabs.TabPages.Add(page);
    }

    private void OnChainChanged(object? sender, MarkovChainChangedEventArgs e)
    {
        // Name/description changes do not affect any result.
        if (e.Kind != MarkovChainChangeKind.Metadata) _chainChanged = true;
    }

    private void OnValidationChanged(object? sender, EventArgs e)
    {
        var validation = _validation.Validation;
        bool usable = validation.IsValid && _chain.StateCount > 0;
        _banner.Visible = !usable;
        _banner.Text = $"⚠  The chain is not valid ({validation.Summary}). Fix it in the Editor tab to analyse it.";

        if (!usable)
        {
            if (_analyzer is null && !_chainChanged) return;
            _analyzer = null;
            _chainChanged = true;
        }
        else if (_analyzer is null || _chainChanged)
        {
            _analyzer = new MarkovChainAnalyzer(_chain);
            _chainChanged = false;
        }
        else
        {
            return; // nothing changed
        }

        foreach (var panel in _panels)
            panel.ShowAnalysis(_analyzer);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _chain.Changed -= OnChainChanged;
            _validation.ValidationChanged -= OnValidationChanged;
        }
        base.Dispose(disposing);
    }
}
