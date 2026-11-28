using MarkovStudio.Models;

namespace MarkovStudio.UI.Estimation;

/// <summary>Dialog that builds a new chain from observed data (see <see cref="EstimationPanel"/>).</summary>
internal sealed class EstimateFromDataForm : Form
{
    private readonly EstimationPanel _panel = new() { Dock = DockStyle.Fill };
    private readonly Button _create = new() { Text = "Create chain", AutoSize = true, FlatStyle = FlatStyle.System, DialogResult = DialogResult.OK };

    public EstimateFromDataForm()
    {
        Text = "New chain from data — Markov Studio";
        Size = new Size(1150, 720);
        MinimumSize = new Size(820, 520);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MinimizeBox = false;
        Font = Theme.UiFont;
        BackColor = Theme.Background;

        var cancel = new Button { Text = "Cancel", AutoSize = true, FlatStyle = FlatStyle.System, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(10, 8, 10, 8),
            BackColor = Theme.Surface,
        };
        buttons.Controls.Add(cancel);
        buttons.Controls.Add(_create);

        Controls.Add(_panel);
        Controls.Add(buttons);
        AcceptButton = _create;
        CancelButton = cancel;

        _panel.ResultChanged += (_, _) => _create.Enabled = _panel.Result is not null;
        _create.Enabled = _panel.Result is not null;
    }

    /// <summary>The estimated chain after the dialog closed with OK.</summary>
    public MarkovChain? EstimatedChain => _panel.Result?.Chain;

    /// <summary>True when the estimated chain is valid.</summary>
    public bool IsValid => _panel.Result?.Validation.IsValid ?? false;
}
