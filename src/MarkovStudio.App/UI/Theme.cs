using MarkovStudio.Models;

namespace MarkovStudio.UI;

/// <summary>
/// Central palette, fonts and control styling so every view looks consistent.
/// Later stages (graph control, charts) reuse the same colours.
/// </summary>
internal static class Theme
{
    // ---- palette -----------------------------------------------------------------------
    public static readonly Color Surface = Color.White;
    public static readonly Color Background = Color.FromArgb(248, 249, 251);
    public static readonly Color Border = Color.FromArgb(222, 226, 232);
    public static readonly Color GridLine = Color.FromArgb(229, 231, 235);
    public static readonly Color HeaderBack = Color.FromArgb(243, 244, 246);
    public static readonly Color HeaderFore = Color.FromArgb(55, 65, 81);
    public static readonly Color MutedText = Color.FromArgb(107, 114, 128);
    public static readonly Color Accent = Color.FromArgb(37, 99, 235);
    public static readonly Color SelectionBack = Color.FromArgb(219, 234, 254);
    public static readonly Color DiagonalBack = Color.FromArgb(247, 248, 252);
    public static readonly Color ZeroText = Color.FromArgb(170, 176, 186);

    public static readonly Color ErrorBack = Color.FromArgb(254, 226, 226);
    public static readonly Color ErrorSelectionBack = Color.FromArgb(252, 165, 165);
    public static readonly Color ErrorText = Color.FromArgb(153, 27, 27);
    public static readonly Color WarningBack = Color.FromArgb(254, 243, 199);
    public static readonly Color WarningSelectionBack = Color.FromArgb(253, 224, 71);
    public static readonly Color WarningText = Color.FromArgb(146, 64, 14);
    public static readonly Color SuccessText = Color.FromArgb(21, 128, 61);

    // ---- fonts -------------------------------------------------------------------------
    public static readonly Font UiFont = new("Segoe UI", 9.75f);
    public static readonly Font UiBoldFont = new("Segoe UI Semibold", 9.75f);
    public static readonly Font SectionFont = new("Segoe UI Semibold", 11f);
    public static readonly Font NumberFont = new("Consolas", 10.5f);
    public static readonly Font NumberBoldFont = new("Consolas", 10.5f, FontStyle.Bold);

    /// <summary>Name shown for a state in headers; empty names get a visible placeholder.</summary>
    public static string DisplayName(State state, int index)
        => string.IsNullOrWhiteSpace(state.Name) ? $"(unnamed #{index + 1})" : state.Name;

    /// <summary>Applies the application's flat look to a <see cref="DataGridView"/>.</summary>
    public static void StyleGrid(DataGridView grid)
    {
        grid.BorderStyle = BorderStyle.None;
        grid.BackgroundColor = Surface;
        grid.GridColor = GridLine;
        grid.Font = UiFont;
        grid.EnableHeadersVisualStyles = false;

        grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
        grid.ColumnHeadersHeight = 34;
        grid.ColumnHeadersDefaultCellStyle.BackColor = HeaderBack;
        grid.ColumnHeadersDefaultCellStyle.ForeColor = HeaderFore;
        grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = HeaderBack;
        grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = HeaderFore;
        grid.ColumnHeadersDefaultCellStyle.Font = UiBoldFont;
        grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;

        grid.RowHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
        grid.RowHeadersDefaultCellStyle.BackColor = HeaderBack;
        grid.RowHeadersDefaultCellStyle.ForeColor = HeaderFore;
        grid.RowHeadersDefaultCellStyle.SelectionBackColor = SelectionBack;
        grid.RowHeadersDefaultCellStyle.SelectionForeColor = HeaderFore;
        grid.RowHeadersDefaultCellStyle.Font = UiBoldFont;
        grid.RowHeadersDefaultCellStyle.Padding = new Padding(6, 0, 6, 0);

        grid.DefaultCellStyle.SelectionBackColor = SelectionBack;
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        grid.DefaultCellStyle.Padding = new Padding(4, 0, 4, 0);
        grid.RowTemplate.Height = 30;

        grid.AllowUserToAddRows = false;
        grid.AllowUserToDeleteRows = false;
        grid.AllowUserToResizeRows = false;
        grid.AllowUserToOrderColumns = false;
        grid.EditMode = DataGridViewEditMode.EditOnKeystrokeOrF2;
        grid.ShowCellToolTips = true;
        grid.ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableWithoutHeaderText;
    }

    /// <summary>Creates a bold section title label docked to the top of a container.</summary>
    public static Label CreateSectionHeader(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Top,
        Height = 30,
        Font = SectionFont,
        ForeColor = HeaderFore,
        TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(2, 0, 0, 0),
    };

    /// <summary>Creates a muted one-line hint label docked to the top of a container.</summary>
    public static Label CreateHint(string text) => new()
    {
        Text = text,
        Dock = DockStyle.Top,
        Height = 24,
        ForeColor = MutedText,
        TextAlign = ContentAlignment.TopLeft,
        AutoEllipsis = true,
    };
}
