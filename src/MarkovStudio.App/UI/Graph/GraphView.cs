using System.Globalization;
using MarkovStudio.Data;
using MarkovStudio.Models;
using MarkovStudio.Validation;
using MarkovStudio.Visualization;

namespace MarkovStudio.UI.Graph;

/// <summary>
/// The "Graph" workspace: a toolbar, the <see cref="MarkovGraphControl"/> and a side panel with
/// the selected state's outgoing and incoming transitions.
/// </summary>
/// <remarks>
/// The view listens to <see cref="MarkovChain.Changed"/> and rebuilds the graph from the model via
/// <see cref="GraphBuilder"/>, passing the previous graph so manual node positions are kept.
/// Rebuilds are coalesced with <c>BeginInvoke</c>, so a batch of edits causes a single redraw.
/// </remarks>
internal sealed class GraphView : UserControl
{
    private readonly MarkovChain _chain;
    private readonly MarkovGraphControl _graphControl = new() { Dock = DockStyle.Fill };

    private readonly Label _invalidBanner = new()
    {
        Dock = DockStyle.Top,
        Height = 30,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(12, 0, 0, 0),
        BackColor = Theme.WarningBack,
        ForeColor = Theme.WarningText,
        Visible = false,
    };

    private readonly ToolStripLabel _zoomLabel = new() { Alignment = ToolStripItemAlignment.Right, ForeColor = Theme.MutedText };

    // Side panel
    private readonly Label _stateTitle = new() { Dock = DockStyle.Top, Height = 34, Font = Theme.SectionFont, ForeColor = Theme.HeaderFore, AutoEllipsis = true };
    private readonly Label _stateDescription = new() { Dock = DockStyle.Top, Height = 40, ForeColor = Theme.MutedText, AutoEllipsis = true };
    private readonly Label _stateFacts = new() { Dock = DockStyle.Top, Height = 46, Font = Theme.UiFont };
    private readonly ListView _outgoingList = CreateTransitionList("To");
    private readonly ListView _incomingList = CreateTransitionList("From");

    private bool _rebuildScheduled;

    public GraphView(MarkovChain chain)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
        BackColor = Theme.Background;
        Font = Theme.UiFont;

        BuildLayout();

        _chain.Changed += OnChainChanged;
        _graphControl.SelectionChanged += (_, _) => UpdateSidePanel();
        _graphControl.ZoomChanged += (_, _) => _zoomLabel.Text = $"Zoom {_graphControl.Zoom * 100:0}%";
        _outgoingList.ItemActivate += (_, _) => SelectFromList(_outgoingList);
        _incomingList.ItemActivate += (_, _) => SelectFromList(_incomingList);

        RebuildGraph(keepPositions: false);
    }

    // ================================================================== layout

    private void BuildLayout()
    {
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            FixedPanel = FixedPanel.Panel2,
            BackColor = Theme.Border,
            SplitterWidth = 1,
        };

        var graphHost = new Panel { Dock = DockStyle.Fill };
        graphHost.Controls.Add(_graphControl);
        graphHost.Controls.Add(_invalidBanner);
        split.Panel1.Controls.Add(graphHost);
        split.Panel2.Controls.Add(BuildSidePanel());

        Controls.Add(split);
        Controls.Add(BuildToolbar());

        // The splitter can only be positioned once the control has a size.
        HandleCreated += (_, _) =>
        {
            split.Panel2MinSize = 240;
            split.SplitterDistance = Math.Max(split.Panel1MinSize, split.Width - 310);
        };
    }

    private ToolStrip BuildToolbar()
    {
        var toolbar = new ToolStrip
        {
            GripStyle = ToolStripGripStyle.Hidden,
            Padding = new Padding(8, 4, 8, 4),
            BackColor = Theme.Surface,
            RenderMode = ToolStripRenderMode.System,
        };

        void Add(string text, string tip, Action action)
        {
            var button = new ToolStripButton(text) { ToolTipText = tip, Padding = new Padding(4, 2, 4, 2) };
            button.Click += (_, _) => action();
            toolbar.Items.Add(button);
        }

        Add("＋ Zoom in", "Zoom in (+)", _graphControl.ZoomIn);
        Add("− Zoom out", "Zoom out (−)", _graphControl.ZoomOut);
        Add("Fit to view", "Show the whole graph (0 or double-click the background)", _graphControl.ZoomToFit);
        toolbar.Items.Add(new ToolStripSeparator());
        Add("Reset layout", "Arrange all states on a circle again", () => RebuildGraph(keepPositions: false));
        toolbar.Items.Add(new ToolStripSeparator());

        var labels = new ToolStripButton("Show probabilities") { CheckOnClick = true, Checked = true, ToolTipText = "Show or hide the probability labels on edges" };
        labels.CheckedChanged += (_, _) => _graphControl.ShowProbabilities = labels.Checked;
        toolbar.Items.Add(labels);

        toolbar.Items.Add(_zoomLabel);
        return toolbar;
    }

    private Control BuildSidePanel()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 7,
            Padding = new Padding(12, 8, 12, 12),
            BackColor = Theme.Surface,
        };
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 55));
        panel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 45));

        _stateTitle.Dock = _stateDescription.Dock = _stateFacts.Dock = DockStyle.Fill;
        panel.Controls.Add(_stateTitle, 0, 0);
        panel.Controls.Add(_stateDescription, 0, 1);
        panel.Controls.Add(_stateFacts, 0, 2);
        panel.Controls.Add(CreateListHeader("Outgoing transitions", Theme.Accent), 0, 3);
        panel.Controls.Add(_outgoingList, 0, 4);
        panel.Controls.Add(CreateListHeader("Incoming transitions", Color.FromArgb(234, 88, 12)), 0, 5);
        panel.Controls.Add(_incomingList, 0, 6);
        return panel;
    }

    private static Label CreateListHeader(string text, Color color) => new()
    {
        Text = text,
        Dock = DockStyle.Fill,
        Height = 28,
        Font = Theme.UiBoldFont,
        ForeColor = color,
        TextAlign = ContentAlignment.BottomLeft,
    };

    private static ListView CreateTransitionList(string stateColumn)
    {
        var list = new ListView
        {
            Dock = DockStyle.Fill,
            View = View.Details,
            FullRowSelect = true,
            MultiSelect = false,
            HeaderStyle = ColumnHeaderStyle.Nonclickable,
            BorderStyle = BorderStyle.FixedSingle,
        };
        list.Columns.Add(stateColumn, 150);
        list.Columns.Add("Probability", 90, HorizontalAlignment.Right);
        list.Resize += (_, _) => list.Columns[0].Width = Math.Max(80, list.ClientSize.Width - list.Columns[1].Width - 4);
        return list;
    }

    // ================================================================== model → view

    private void OnChainChanged(object? sender, MarkovChainChangedEventArgs e)
    {
        if (_rebuildScheduled) return;
        if (!IsHandleCreated)
        {
            RebuildGraph(keepPositions: true);
            return;
        }
        _rebuildScheduled = true;
        BeginInvoke((MethodInvoker)(() =>
        {
            _rebuildScheduled = false;
            RebuildGraph(keepPositions: true);
        }));
    }

    /// <summary>Regenerates the graph from the model; optionally keeps the current node positions.</summary>
    private void RebuildGraph(bool keepPositions)
    {
        _graphControl.Graph = GraphBuilder.Build(_chain, keepPositions ? _graphControl.Graph : null);

        var validation = MarkovChainValidator.Default.Validate(_chain);
        _invalidBanner.Visible = !validation.IsValid && _chain.StateCount > 0;
        _invalidBanner.Text = $"⚠  The chain is not valid ({validation.Summary}). The graph shows the values as currently entered — fix them in the Editor tab.";

        UpdateSidePanel();
    }

    private void UpdateSidePanel()
    {
        var node = _graphControl.SelectedNode;
        _outgoingList.BeginUpdate();
        _incomingList.BeginUpdate();
        _outgoingList.Items.Clear();
        _incomingList.Items.Clear();

        if (node is null)
        {
            _stateTitle.Text = "No state selected";
            _stateDescription.Text = "Click a state in the graph to see its transition probabilities.";
            _stateFacts.Text = string.Empty;
        }
        else
        {
            var graph = _graphControl.Graph;
            _stateTitle.Text = node.Label;
            _stateDescription.Text = string.IsNullOrWhiteSpace(node.Description) ? "No description." : node.Description;

            double rowSum = NumericSum.Compensated(graph.OutgoingEdges(node).Select(e => e.Probability).ToArray());
            var facts = new List<string>
            {
                $"π₀ = {GraphStyle.FormatProbability(node.InitialProbability)}   ·   Σ outgoing = {ProbabilityText.Format(Math.Round(rowSum, 10))}",
            };
            if (node.IsAbsorbing) facts.Add("Absorbing state (P = 1 to itself)");
            _stateFacts.Text = string.Join(Environment.NewLine, facts);

            foreach (var edge in graph.OutgoingEdges(node).OrderByDescending(e => e.Probability))
                _outgoingList.Items.Add(CreateItem(edge.IsSelfLoop ? $"{edge.To.Label} (stay)" : edge.To.Label, edge.Probability, edge.To));

            foreach (var edge in graph.IncomingEdges(node).OrderByDescending(e => e.Probability))
                _incomingList.Items.Add(CreateItem(edge.From.Label, edge.Probability, edge.From));
        }

        _outgoingList.EndUpdate();
        _incomingList.EndUpdate();
    }

    private static ListViewItem CreateItem(string label, double probability, GraphNode target)
    {
        var item = new ListViewItem(label) { Tag = target };
        item.SubItems.Add(probability.ToString("0.####", CultureInfo.InvariantCulture));
        return item;
    }

    /// <summary>Double-clicking a transition jumps to the state at its other end.</summary>
    private void SelectFromList(ListView list)
    {
        if (list.SelectedItems.Count == 1 && list.SelectedItems[0].Tag is GraphNode target)
            _graphControl.SelectState(target.StateId);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _chain.Changed -= OnChainChanged;
        base.Dispose(disposing);
    }
}
