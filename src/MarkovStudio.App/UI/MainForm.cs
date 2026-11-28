using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Services;
using MarkovStudio.UI.Analysis;
using MarkovStudio.UI.Editor;
using MarkovStudio.UI.Estimation;
using MarkovStudio.UI.Graph;
using MarkovStudio.UI.Simulation;

namespace MarkovStudio.UI;

/// <summary>
/// Application shell: menu, one tab per workspace (Editor, Graph, Simulation, Analysis) and a
/// status bar. It owns the single <see cref="MarkovChain"/> instance shared by all views and the
/// document-level commands (new, open, save, import/export, examples, reset).
/// </summary>
/// <remarks>
/// Each workspace is a dedicated <see cref="UserControl"/>; this form only coordinates them.
/// File parsing and validation live in <c>MarkovStudio.Services</c>; this form only decides what
/// to ask the user.
/// </remarks>
public sealed class MainForm : Form
{
    private const string JsonFilter = "Markov Studio chain (*.json)|*.json";
    private const string CsvFilter = "CSV matrix (*.csv)|*.csv";

    /// <summary>The chain being edited. The instance never changes; loading copies data into it.</summary>
    private readonly MarkovChain _chain = new();

    /// <summary>Copy of the chain as it was last created, loaded or saved; "Reset" returns to it.</summary>
    private MarkovChain _baseline = new();

    /// <summary>The JSON file the chain was loaded from or saved to, or null for an unsaved chain.</summary>
    private string? _currentPath;

    /// <summary>True when the chain was edited since it was last created, loaded or saved.</summary>
    private bool _isModified;

    /// <summary>Suppresses the "modified" flag while the form itself replaces the chain.</summary>
    private bool _replacingChain;

    private readonly string? _startupPath;
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Padding = new Point(14, 5) };
    private readonly EditorView _editor;
    private readonly ToolStripStatusLabel _statusLabel = new() { TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _noticeLabel = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Theme.MutedText };
    private readonly ToolStripStatusLabel _validationLabel = new() { TextAlign = ContentAlignment.MiddleRight };

    /// <param name="startupPath">Optional .json or .csv file to open on start (e.g. from the command line).</param>
    public MainForm(string? startupPath = null)
    {
        _startupPath = startupPath;
        Text = "Markov Studio";
        MinimumSize = new Size(1000, 640);
        Size = new Size(1280, 820);
        StartPosition = FormStartPosition.CenterScreen;
        Font = Theme.UiFont;
        BackColor = Theme.Background;
        AllowDrop = true;

        _editor = new EditorView(_chain) { Dock = DockStyle.Fill };
        _editor.EstimateFromDataRequested += (_, _) => NewChainFromData();
        _editor.ValidationChanged += (_, _) => UpdateStatus();
        _chain.Changed += (_, _) =>
        {
            if (!_replacingChain) _isModified = true;
            UpdateTitle();
        };

        BuildLayout();
        ReplaceChain(ExampleChains.Weather(), path: null);
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        if (!string.IsNullOrWhiteSpace(_startupPath))
            OpenPath(_startupPath, confirm: false);
    }

    // ================================================================== layout

    private void BuildLayout()
    {
        AddTab("Editor", _editor);
        AddTab("Graph", new GraphView(_chain) { Dock = DockStyle.Fill });
        AddTab("Simulation", new SimulationView(_chain, _editor) { Dock = DockStyle.Fill });
        AddTab("Analysis", new AnalysisView(_chain, _editor) { Dock = DockStyle.Fill });

        var status = new StatusStrip { SizingGrip = true };
        status.Items.Add(_statusLabel);
        status.Items.Add(_noticeLabel);
        status.Items.Add(_validationLabel);

        // Docking order: fill control first, then edge-docked controls.
        Controls.Add(_tabs);
        Controls.Add(status);
        Controls.Add(BuildMenu());
    }

    private void AddTab(string title, Control content)
    {
        var page = new TabPage(title) { BackColor = Theme.Background };
        page.Controls.Add(content);
        _tabs.TabPages.Add(page);
    }

    private MenuStrip BuildMenu()
    {
        var menu = new MenuStrip();

        var file = new ToolStripMenuItem("&File");
        file.DropDownItems.Add(new ToolStripMenuItem("&New chain", null, (_, _) => NewChain(), Keys.Control | Keys.N));
        file.DropDownItems.Add(new ToolStripMenuItem("New chain from &data…", null, (_, _) => NewChainFromData(), Keys.Control | Keys.D)
        {
            ToolTipText = "Estimate the transition matrix from observed sequences or a table of transition counts.",
        });
        file.DropDownItems.Add(new ToolStripMenuItem("&Open…", null, (_, _) => Open(), Keys.Control | Keys.O));
        file.DropDownItems.Add(new ToolStripMenuItem("&Save", null, (_, _) => Save(), Keys.Control | Keys.S));
        file.DropDownItems.Add(new ToolStripMenuItem("Save &As…", null, (_, _) => SaveAs(), Keys.Control | Keys.Shift | Keys.S));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("&Import matrix from CSV…", null, (_, _) => ImportCsv()));
        file.DropDownItems.Add(new ToolStripMenuItem("&Export matrix to CSV…", null, (_, _) => ExportCsv()));
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("&Reset to last saved", null, (_, _) => ResetChain(), Keys.Control | Keys.Shift | Keys.R)
        {
            ToolTipText = "Discard all edits and return to the chain as it was last created, opened or saved.",
        });
        file.DropDownItems.Add(new ToolStripSeparator());
        file.DropDownItems.Add(new ToolStripMenuItem("E&xit", null, (_, _) => Close()));

        var examples = new ToolStripMenuItem("E&xamples");
        foreach (var example in ExampleChains.All)
            examples.DropDownItems.Add(new ToolStripMenuItem(example.Title, null, (_, _) => LoadExample(example)));

        menu.Items.Add(file);
        menu.Items.Add(examples);
        MainMenuStrip = menu;
        return menu;
    }

    // ================================================================== document commands

    private void NewChain()
    {
        if (!ConfirmDiscardChanges()) return;
        var chain = new MarkovChain();
        chain.AddState("S1");
        chain.AddState("S2");
        ReplaceChain(chain, path: null);
        ShowNotice("New chain created.");
    }

    /// <summary>Lets the user paste observed data and replaces the chain with the estimated one.</summary>
    private void NewChainFromData()
    {
        if (!ConfirmDiscardChanges()) return;
        using var dialog = new EstimateFromDataForm();
        if (dialog.ShowDialog(this) != DialogResult.OK || dialog.EstimatedChain is not { } chain) return;

        ReplaceChain(chain, path: null);
        _isModified = true; // a new, unsaved chain
        UpdateTitle();
        ShowNotice(dialog.IsValid
            ? "Chain estimated from data. Review it in the Editor or Graph tab."
            : "Chain estimated from data, but it is not valid yet; fix the highlighted rows in the Editor.");
        _tabs.SelectedIndex = 0;
    }

    private void LoadExample(ExampleChain example)
    {
        if (!ConfirmDiscardChanges()) return;
        ReplaceChain(example.Create(), path: null);
        ShowNotice($"Example “{example.Title}” loaded.");
    }

    private void ResetChain()
    {
        if (_isModified && ConfirmDiscardChanges(offerSave: false))
            ReplaceChain(_baseline.Clone(), _currentPath);
    }

    private void Open()
    {
        if (!ConfirmDiscardChanges()) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Open Markov chain",
            Filter = $"Markov chains (*.json;*.csv)|*.json;*.csv|{JsonFilter}|{CsvFilter}|All files (*.*)|*.*",
            InitialDirectory = DefaultDirectory(),
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            OpenPath(dialog.FileName, confirm: false);
    }

    private void ImportCsv()
    {
        if (!ConfirmDiscardChanges()) return;
        using var dialog = new OpenFileDialog
        {
            Title = "Import transition matrix from CSV",
            Filter = $"{CsvFilter}|Text files (*.txt;*.tsv)|*.txt;*.tsv|All files (*.*)|*.*",
            InitialDirectory = DefaultDirectory(),
        };
        if (dialog.ShowDialog(this) == DialogResult.OK)
            OpenPath(dialog.FileName, confirm: false, forceCsv: true);
    }

    /// <summary>Opens a .json chain or imports a CSV matrix, validating before accepting it.</summary>
    private void OpenPath(string path, bool confirm, bool forceCsv = false)
    {
        if (confirm && !ConfirmDiscardChanges()) return;

        bool isCsv = forceCsv || !string.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase);
        ChainImportResult result;
        try
        {
            result = isCsv ? MatrixCsv.ImportFromFile(path) : MarkovChainSerializer.Load(path);
        }
        catch (MarkovChainFileException ex)
        {
            ShowError($"“{Path.GetFileName(path)}” could not be opened.", ex.Message);
            return;
        }

        if (!result.Validation.IsValid)
        {
            var errors = result.Validation.Errors.Take(6).Select(e => "• " + e.Message).ToList();
            int more = result.Validation.Errors.Count() - errors.Count;
            if (more > 0) errors.Add($"• …and {more} more.");

            var answer = MessageBox.Show(this,
                $"“{Path.GetFileName(path)}” was read, but the Markov chain it contains is not valid:\n\n{string.Join("\n", errors)}\n\n" +
                "Open it anyway so you can fix it in the editor?",
                "Invalid chain", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2);
            if (answer != DialogResult.Yes) return;
        }

        // A CSV import is a new, unsaved chain; only .json files become the current document.
        ReplaceChain(result.Chain, isCsv ? null : path);
        if (isCsv) _isModified = true;
        UpdateTitle();

        string action = isCsv ? "Imported" : "Opened";
        ShowNotice(string.Join("  ", new[] { $"{action} {Path.GetFileName(path)}." }.Concat(result.Notes)));
        if (!result.Validation.IsValid) _tabs.SelectedIndex = 0; // go fix it
    }

    private bool Save() => _currentPath is null ? SaveAs() : SaveTo(_currentPath);

    private bool SaveAs()
    {
        using var dialog = new SaveFileDialog
        {
            Title = "Save Markov chain",
            Filter = JsonFilter,
            DefaultExt = "json",
            AddExtension = true,
            FileName = _currentPath is null ? SafeFileName(_chain.Name) + ".json" : Path.GetFileName(_currentPath),
            InitialDirectory = _currentPath is null ? DefaultDirectory() : Path.GetDirectoryName(_currentPath),
        };
        return dialog.ShowDialog(this) == DialogResult.OK && SaveTo(dialog.FileName);
    }

    private bool SaveTo(string path)
    {
        if (!ConfirmSavingCurrentState("save")) return false;
        try
        {
            MarkovChainSerializer.Save(_chain, path);
        }
        catch (Exception ex) when (ex is MarkovChainFileException or IOException or UnauthorizedAccessException)
        {
            ShowError($"The chain could not be saved to “{Path.GetFileName(path)}”.", ex.Message);
            return false;
        }

        _currentPath = path;
        _baseline = _chain.Clone();
        _isModified = false;
        UpdateTitle();
        ShowNotice($"Saved to {Path.GetFileName(path)}.");
        return true;
    }

    private void ExportCsv()
    {
        if (!ConfirmSavingCurrentState("export")) return;
        using var dialog = new SaveFileDialog
        {
            Title = "Export transition matrix to CSV",
            Filter = CsvFilter,
            DefaultExt = "csv",
            AddExtension = true,
            FileName = SafeFileName(_chain.Name) + ".csv",
            InitialDirectory = _currentPath is null ? DefaultDirectory() : Path.GetDirectoryName(_currentPath),
        };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        try
        {
            MatrixCsv.ExportToFile(_chain, dialog.FileName);
            ShowNotice($"Matrix exported to {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ShowError("The matrix could not be exported.", ex.Message);
        }
    }

    /// <summary>
    /// Warns before writing a chain that is invalid or has unparsed cells. Saving an invalid chain is
    /// allowed (so work in progress is never lost), but never silently.
    /// </summary>
    private bool ConfirmSavingCurrentState(string verb)
    {
        var warnings = new List<string>();
        if (_editor.HasPendingInput)
            warnings.Add("Some cells contain text that is not a number. Those cells keep their last valid value in the file.");
        if (!_editor.Validation.IsValid)
            warnings.Add($"The chain is not valid ({_editor.Validation.Summary}). It will be written exactly as it is, so you can continue fixing it later.");
        if (warnings.Count == 0) return true;

        return MessageBox.Show(this, string.Join("\n\n", warnings) + $"\n\n{char.ToUpper(verb[0]) + verb[1..]} anyway?",
            "Markov Studio", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
    }

    /// <summary>Copies <paramref name="source"/> into the shared chain and makes it the new baseline.</summary>
    private void ReplaceChain(MarkovChain source, string? path)
    {
        _replacingChain = true;
        try
        {
            _editor.ClearPendingInput();
            _chain.CopyFrom(source);
            _baseline = source.Clone();
            _currentPath = path;
            _isModified = false;
        }
        finally
        {
            _replacingChain = false;
        }
        UpdateTitle();
    }

    /// <summary>Asks what to do with unsaved changes. Returns false when the user cancels.</summary>
    private bool ConfirmDiscardChanges(bool offerSave = true)
    {
        if (!_isModified) return true;

        if (!offerSave)
        {
            return MessageBox.Show(this, "Discard all changes since the chain was last saved or opened?", "Markov Studio",
                MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.OK;
        }

        var answer = MessageBox.Show(this, $"Save changes to “{DocumentName}”?", "Markov Studio",
            MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button1);
        return answer switch
        {
            DialogResult.Yes => Save(),
            DialogResult.No => true,
            _ => false,
        };
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (e.CloseReason == CloseReason.UserClosing && !ConfirmDiscardChanges())
            e.Cancel = true;
    }

    // ================================================================== drag & drop

    protected override void OnDragEnter(DragEventArgs e)
    {
        base.OnDragEnter(e);
        e.Effect = DroppedFile(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
    }

    protected override void OnDragDrop(DragEventArgs e)
    {
        base.OnDragDrop(e);
        if (DroppedFile(e) is string path)
            BeginInvoke((MethodInvoker)(() => OpenPath(path, confirm: true))); // let the drag operation finish first
    }

    private static string? DroppedFile(DragEventArgs e)
    {
        if (e.Data?.GetData(DataFormats.FileDrop) is not string[] { Length: 1 } files) return null;
        string extension = Path.GetExtension(files[0]).ToLowerInvariant();
        return extension is ".json" or ".csv" ? files[0] : null;
    }

    // ================================================================== helpers

    private string DocumentName => _currentPath is null ? _chain.Name : Path.GetFileName(_currentPath);

    private static string DefaultDirectory() => Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        string safe = new(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray());
        return string.IsNullOrWhiteSpace(safe) ? "markov-chain" : safe.Trim();
    }

    private void ShowError(string title, string details)
        => MessageBox.Show(this, $"{title}\n\n{details}", "Markov Studio", MessageBoxButtons.OK, MessageBoxIcon.Error);

    private void ShowNotice(string text) => _noticeLabel.Text = text;

    private void UpdateTitle()
    {
        string file = _currentPath is null ? "" : $" ({Path.GetFileName(_currentPath)})";
        Text = $"{_chain.Name}{file}{(_isModified ? " *" : "")} — Markov Studio";
    }

    private void UpdateStatus()
    {
        var validation = _editor.Validation;
        _statusLabel.Text = $"{_chain.StateCount} states · {_chain.GetTransitions().Count} non-zero transitions";
        _validationLabel.Text = validation.IsValid ? $"✓ {validation.Summary}" : $"✗ {validation.Summary}";
        _validationLabel.ForeColor = validation.IsValid ? Theme.SuccessText : Theme.ErrorText;
    }
}
