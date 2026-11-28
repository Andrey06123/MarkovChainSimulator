using MarkovStudio.UI;

namespace MarkovStudio;

internal static class Program
{
    /// <summary>The main entry point for Markov Studio.</summary>
    /// <param name="args">Optionally the path of a .json chain or .csv matrix to open.</param>
    [STAThread]
    private static void Main(string[] args)
    {
        // Applies high-DPI mode, visual styles and default font from the project settings.
        ApplicationConfiguration.Initialize();

        // Never vanish silently: unexpected errors on the UI thread are shown to the user, and the
        // application keeps running when possible.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ShowUnexpectedError(e.Exception, canContinue: true);

        MainForm form;
        try
        {
            form = new MainForm(args.FirstOrDefault());
        }
        catch (Exception ex)
        {
            ShowUnexpectedError(ex, canContinue: false);
            return;
        }
        Application.Run(form);
    }

    private static void ShowUnexpectedError(Exception exception, bool canContinue)
    {
        string message =
            "An unexpected error occurred" + (canContinue ? ". You can continue working, but save your chain soon." : " while starting Markov Studio.") +
            $"\n\n{exception.GetType().Name}: {exception.Message}\n\n{exception.StackTrace}";
        MessageBox.Show(message, "Markov Studio — unexpected error", MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
