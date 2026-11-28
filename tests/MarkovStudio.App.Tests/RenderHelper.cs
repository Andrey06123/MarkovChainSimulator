namespace MarkovStudio.App.Tests;

/// <summary>
/// Helpers for rendering controls offscreen. No window is ever activated and no input is simulated.
/// Set MARKOV_RENDER_DIR to save PNG snapshots for visual inspection.
/// </summary>
internal static class RenderHelper
{
    /// <summary>Hosts <paramref name="content"/> in a non-activated form far outside the desktop and renders it.</summary>
    public static void RenderHosted(Control content, Size size, string fileName, Action<Control>? beforeRender = null)
    {
        // Same as in the running application (Application.Run installs it): async continuations
        // and Progress<T> callbacks return to this UI thread instead of xUnit's context.
        var previousContext = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
        try
        {
            RenderHostedCore(content, size, fileName, beforeRender);
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previousContext);
        }
    }

    private static void RenderHostedCore(Control content, Size size, string fileName, Action<Control>? beforeRender)
    {
        using var form = new OffscreenForm { Size = size };
        content.Dock = DockStyle.Fill;
        form.Controls.Add(content);
        form.Show();
        Application.DoEvents();
        beforeRender?.Invoke(content);
        Application.DoEvents();
        Render(form, fileName);
        form.Close();
    }

    public static void Render(Control control, string fileName)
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

    public static T? Find<T>(Control root) where T : Control
        => root.Controls.OfType<T>().FirstOrDefault()
           ?? root.Controls.Cast<Control>().Select(Find<T>).FirstOrDefault(c => c is not null);

    /// <summary>A form shown outside the visible desktop without activation, so it never takes focus.</summary>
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
}
