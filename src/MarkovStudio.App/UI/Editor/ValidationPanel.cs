using MarkovStudio.Validation;

namespace MarkovStudio.UI.Editor;

/// <summary>
/// "Problems" list showing every validation finding. Double-clicking (or pressing Enter on) an
/// item raises <see cref="IssueActivated"/> so the editor can jump to the offending cell.
/// </summary>
internal sealed class ValidationPanel : UserControl
{
    private const int ErrorImage = 0, WarningImage = 1, OkImage = 2;

    private readonly Label _header = Theme.CreateSectionHeader("Problems");
    private readonly ListView _list = new()
    {
        Dock = DockStyle.Fill,
        View = View.Details,
        FullRowSelect = true,
        HeaderStyle = ColumnHeaderStyle.None,
        MultiSelect = false,
        BorderStyle = BorderStyle.FixedSingle,
        ShowItemToolTips = true,
    };

    public ValidationPanel()
    {
        Padding = new Padding(0, 4, 0, 0);
        _list.SmallImageList = CreateIcons();
        _list.Columns.Add("Message");
        _list.Resize += (_, _) => _list.Columns[0].Width = Math.Max(100, _list.ClientSize.Width - 4);
        _list.ItemActivate += (_, _) =>
        {
            if (_list.SelectedItems.Count == 1 && _list.SelectedItems[0].Tag is ValidationIssue issue)
                IssueActivated?.Invoke(this, issue);
        };

        Controls.Add(_list);
        Controls.Add(_header);
    }

    /// <summary>Raised when the user activates a finding.</summary>
    public event EventHandler<ValidationIssue>? IssueActivated;

    /// <summary>Replaces the list contents with the findings in <paramref name="result"/>.</summary>
    public void ShowResult(ValidationResult result)
    {
        _list.BeginUpdate();
        _list.Items.Clear();

        if (result.Issues.Count == 0)
        {
            _list.Items.Add(new ListViewItem("The Markov chain is valid. Every row and the initial distribution sum to 1.", OkImage)
            {
                ForeColor = Theme.SuccessText,
            });
        }
        else
        {
            // Errors first, then warnings; order within each group is detection order.
            foreach (var issue in result.Issues.OrderBy(i => i.Severity))
            {
                _list.Items.Add(new ListViewItem(issue.Message, issue.IsError ? ErrorImage : WarningImage)
                {
                    Tag = issue,
                    ToolTipText = issue.Message + Environment.NewLine + "Double-click to go to the cell.",
                    ForeColor = issue.IsError ? Theme.ErrorText : Theme.WarningText,
                });
            }
        }

        _list.EndUpdate();
        _header.Text = result.Issues.Count == 0 ? "Problems" : $"Problems — {result.Summary}";
        _header.ForeColor = result.IsValid ? Theme.HeaderFore : Theme.ErrorText;
    }

    /// <summary>Draws the small status icons with GDI+ (no image resources needed).</summary>
    private static ImageList CreateIcons()
    {
        var images = new ImageList { ImageSize = new Size(16, 16), ColorDepth = ColorDepth.Depth32Bit };
        images.Images.Add(DrawDot(Color.FromArgb(220, 38, 38), "!"));
        images.Images.Add(DrawDot(Color.FromArgb(217, 119, 6), "!"));
        images.Images.Add(DrawDot(Color.FromArgb(22, 163, 74), "✓"));
        return images;
    }

    private static Bitmap DrawDot(Color color, string glyph)
    {
        var bitmap = new Bitmap(16, 16);
        using var g = Graphics.FromImage(bitmap);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, 1, 1, 14, 14);
        using var font = new Font("Segoe UI", 7.5f, FontStyle.Bold);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(glyph, font, Brushes.White, new RectangleF(0, 0, 16, 16), format);
        return bitmap;
    }
}
