using System.Globalization;
using MarkovStudio.Data;
using MarkovStudio.Estimation;
using MarkovStudio.Services;
using MarkovStudio.UI.Analysis;

namespace MarkovStudio.UI.Estimation;

/// <summary>
/// Lets the user paste observed data (state sequences or a table of transition counts) and shows
/// a live preview of the transition matrix estimated from it.
/// </summary>
internal sealed class EstimationPanel : UserControl
{
    private const string SequenceExample =
        "# One observed sequence per line. Separate states with →, ->, commas, semicolons, tabs or spaces.\r\n" +
        "Sunny → Sunny → Cloudy → Rainy → Rainy → Cloudy → Sunny\r\n" +
        "Cloudy → Cloudy → Sunny → Sunny → Sunny → Cloudy\r\n" +
        "Rainy → Cloudy → Rainy → Rainy → Sunny → Sunny\r\n";

    private const string CountsExample =
        "From \\ To;Sunny;Cloudy;Rainy\r\n" +
        "Sunny;70;20;10\r\n" +
        "Cloudy;15;20;15\r\n" +
        "Rainy;8;20;12\r\n";

    private readonly RadioButton _sequenceMode = new() { Text = "Observed sequences", AutoSize = true, Checked = true, Margin = new Padding(0, 6, 16, 0) };
    private readonly RadioButton _countsMode = new() { Text = "Transition counts table", AutoSize = true, Margin = new Padding(0, 6, 16, 0) };
    private readonly WrappingLabel _inputHint = new() { ForeColor = Theme.MutedText, BackColor = Theme.Background, Padding = new Padding(2, 4, 2, 4) };
    private readonly TextBox _input = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        AcceptsReturn = true,
        AcceptsTab = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = false,
        Font = new Font("Consolas", 10.5f),
    };

    private readonly ComboBox _emptyRows = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 230 };
    private readonly NumericUpDown _smoothing = new() { Minimum = 0, Maximum = 100, DecimalPlaces = 2, Increment = 0.5m, Width = 70, TextAlign = HorizontalAlignment.Right };
    private readonly ComboBox _initial = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 170 };
    private readonly DataGridView _preview = AnalysisUi.CreateGrid(rowHeaders: true);
    private readonly WrappingLabel _summary = new() { Dock = DockStyle.Bottom };
    private readonly System.Windows.Forms.Timer _debounce = new() { Interval = 250 };

    public EstimationPanel()
    {
        BackColor = Theme.Background;
        Font = Theme.UiFont;

        _emptyRows.Items.AddRange(["Make absorbing (stay forever)", "Uniform (all equally likely)", "Leave empty (fix in editor)"]);
        _emptyRows.SelectedIndex = 0;
        _initial.Items.AddRange(["Estimate from data", "Uniform"]);
        _initial.SelectedIndex = 0;

        BuildLayout();
        SetMode(sequences: true, loadExample: true);

        _sequenceMode.CheckedChanged += (_, _) => { if (_sequenceMode.Checked) SetMode(sequences: true, loadExample: _input.Text == CountsExample); };
        _countsMode.CheckedChanged += (_, _) => { if (_countsMode.Checked) SetMode(sequences: false, loadExample: _input.Text == SequenceExample); };
        _input.TextChanged += (_, _) => { _debounce.Stop(); _debounce.Start(); };
        _debounce.Tick += (_, _) => { _debounce.Stop(); Recompute(); };
        _emptyRows.SelectedIndexChanged += (_, _) => Recompute();
        _initial.SelectedIndexChanged += (_, _) => Recompute();
        _smoothing.ValueChanged += (_, _) => Recompute();
    }

    /// <summary>The latest estimate, or null when the input cannot be used.</summary>
    public EstimationResult? Result { get; private set; }

    /// <summary>Raised whenever <see cref="Result"/> changes.</summary>
    public event EventHandler? ResultChanged;

    /// <summary>The raw input text (for tests and file loading).</summary>
    public string InputText
    {
        get => _input.Text;
        set
        {
            _input.Text = value;
            Recompute();
        }
    }

    /// <summary>Switches between sequence and count-table input.</summary>
    public bool SequenceMode
    {
        get => _sequenceMode.Checked;
        set { if (value) _sequenceMode.Checked = true; else _countsMode.Checked = true; }
    }

    // ================================================================== layout

    private void BuildLayout()
    {
        var modeBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(10, 6, 10, 0), BackColor = Theme.Surface, WrapContents = false };
        modeBar.Controls.Add(new Label { Text = "Data:", AutoSize = true, Margin = new Padding(0, 7, 8, 0), Font = Theme.UiBoldFont });
        modeBar.Controls.Add(_sequenceMode);
        modeBar.Controls.Add(_countsMode);
        var loadButton = new Button { Text = "Load file…", AutoSize = true, FlatStyle = FlatStyle.System, Margin = new Padding(8, 2, 6, 0) };
        loadButton.Click += (_, _) => LoadFile();
        var exampleButton = new Button { Text = "Insert example", AutoSize = true, FlatStyle = FlatStyle.System, Margin = new Padding(0, 2, 6, 0) };
        exampleButton.Click += (_, _) => InputText = _sequenceMode.Checked ? SequenceExample : CountsExample;
        modeBar.Controls.Add(loadButton);
        modeBar.Controls.Add(exampleButton);

        // Left: input
        var inputPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 6, 10) };
        var inputHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Surface };
        inputHost.Controls.Add(_input);
        inputPanel.Controls.Add(inputHost);
        inputPanel.Controls.Add(_inputHint);

        // Right: options + preview
        var options = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 72, Padding = new Padding(0, 4, 0, 0), WrapContents = true };
        void AddOption(string label, Control control)
        {
            // Label and control share one auto-sized group so they always wrap together.
            var group = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 14, 2) };
            group.Controls.Add(new Label { Text = label, AutoSize = true, Margin = new Padding(0, 7, 4, 0), ForeColor = Theme.MutedText });
            control.Margin = new Padding(0, 3, 0, 4);
            group.Controls.Add(control);
            options.Controls.Add(group);
        }
        AddOption("States never seen leaving:", _emptyRows);
        AddOption("Smoothing α:", _smoothing);
        AddOption("Initial π(0):", _initial);

        var previewPanel = new Panel { Dock = DockStyle.Fill, Padding = new Padding(6, 4, 10, 10) };
        var previewHost = new Panel { Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Surface };
        previewHost.Controls.Add(_preview);
        previewPanel.Controls.Add(previewHost);
        previewPanel.Controls.Add(_summary);
        previewPanel.Controls.Add(AnalysisUi.CreateCaption("Estimated transition matrix  p̂(i → j) = count(i → j) / n(i)"));
        previewPanel.Controls.Add(options);

        var split = new SplitContainer { Dock = DockStyle.Fill, BackColor = Theme.Border, SplitterWidth = 1 };
        split.Panel1.BackColor = split.Panel2.BackColor = Theme.Background;
        split.Panel1.Controls.Add(inputPanel);
        split.Panel2.Controls.Add(previewPanel);
        HandleCreated += (_, _) => split.SplitterDistance = Math.Clamp(split.Width * 2 / 5, 250, Math.Max(250, split.Width - 350));

        Controls.Add(split);
        Controls.Add(modeBar);
    }

    private void SetMode(bool sequences, bool loadExample)
    {
        _inputHint.Text = sequences
            ? "One observed sequence per line, e.g. “Sunny → Cloudy → Rainy”. Every consecutive pair is counted as one transition; π(0) comes from the first states."
            : "A square table of how often each transition was observed (rows = from, columns = to), e.g. pasted from Excel. Each row is divided by its total.";
        if (loadExample || string.IsNullOrWhiteSpace(_input.Text))
            _input.Text = sequences ? SequenceExample : CountsExample;
        Recompute();
    }

    private void LoadFile()
    {
        using var dialog = new OpenFileDialog
        {
            Title = _sequenceMode.Checked ? "Load observed sequences" : "Load transition counts",
            Filter = "Text and CSV files (*.txt;*.csv;*.tsv)|*.txt;*.csv;*.tsv|All files (*.*)|*.*",
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            InputText = File.ReadAllText(dialog.FileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, "The file could not be read", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    // ================================================================== estimation

    private EstimationOptions CurrentOptions() => new(
        EmptyRows: (EmptyRowHandling)_emptyRows.SelectedIndex,
        Smoothing: (double)_smoothing.Value,
        Initial: (InitialDistributionSource)_initial.SelectedIndex);

    /// <summary>Re-estimates from the current input (also called by tests instead of waiting for the debounce).</summary>
    public void Recompute()
    {
        _debounce.Stop();
        try
        {
            Result = _sequenceMode.Checked
                ? TransitionMatrixEstimator.FromSequences(SequenceParser.Parse(_input.Text), CurrentOptions())
                : EstimateFromCountTable(_input.Text);
            ShowResult(Result);
        }
        catch (MarkovChainFileException ex)
        {
            Result = null;
            _preview.Columns.Clear();
            _summary.ForeColor = Theme.ErrorText;
            _summary.Text = "⚠ " + ex.Message;
        }
        ResultChanged?.Invoke(this, EventArgs.Empty);
    }

    private EstimationResult EstimateFromCountTable(string text)
    {
        var (names, counts, _) = MatrixCsv.ParseMatrix(text);
        return TransitionMatrixEstimator.FromCounts(names, counts, CurrentOptions());
    }

    private void ShowResult(EstimationResult result)
    {
        var chain = result.Chain;
        var names = chain.States.Select(s => s.Name).ToList();
        int k = names.Count;
        var culture = CultureInfo.InvariantCulture;

        AnalysisUi.FillMatrix(_preview, names, names.Concat(["n (observed)"]).ToList(),
            (r, c) => c < k ? chain.GetTransitionProbability(r, c) : result.RowTotals[r],
            heatmap: false);

        for (int r = 0; r < k; r++)
        {
            for (int c = 0; c < k; c++)
            {
                double p = chain.GetTransitionProbability(r, c);
                double se = TransitionMatrixEstimator.StandardError(p, result.RowTotals[r]);
                var cell = _preview[c, r];
                cell.ToolTipText = string.Create(culture,
                    $"{names[r]} → {names[c]}: observed {result.Counts[r, c]:0.##} of {result.RowTotals[r]:0.##} times") +
                    (double.IsNaN(se) ? "" : string.Create(culture, $"\np̂ = {p:0.####} ± {se:0.####} (standard error)"));
                if (p == 0) cell.Style.ForeColor = Theme.ZeroText;
            }

            var countCell = _preview[k, r];
            countCell.Value = result.RowTotals[r].ToString("0.##", culture);
            countCell.Style.BackColor = Theme.HeaderBack;
            countCell.Style.ForeColor = result.RowTotals[r] == 0 ? Theme.WarningText : Theme.MutedText;
            countCell.ToolTipText = "Number of observed transitions out of this state. Estimates from few observations are unreliable.";
            if (result.EmptyRows.Contains(r)) _preview.Rows[r].HeaderCell.Style.ForeColor = Theme.WarningText;
        }

        var lines = new List<string>(result.Notes);
        int sparseRows = Enumerable.Range(0, k).Count(i => result.RowTotals[i] is > 0 and < 10);
        if (sparseRows > 0)
            lines.Add($"{sparseRows} state(s) have fewer than 10 observed transitions; their probabilities are rough estimates (hover a cell for its standard error).");
        lines.Add(result.Validation.IsValid
            ? "✓ The estimated chain is valid."
            : $"⚠ The estimated chain is not valid yet ({result.Validation.Summary}); you can fix it in the editor.");

        _summary.ForeColor = result.Validation.IsValid ? Theme.HeaderFore : Theme.WarningText;
        _summary.Text = string.Join(Environment.NewLine, lines);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _debounce.Dispose();
        base.Dispose(disposing);
    }
}
