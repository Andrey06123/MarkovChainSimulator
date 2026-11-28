using MarkovStudio.UI;

namespace MarkovStudio.App.Tests;

/// <summary>
/// Startup regression tests. The form is constructed but never shown, so no window appears and no
/// focus is taken. Construction alone runs the real startup path: building every view and loading
/// the default example while the controls still have no size.
/// </summary>
public class MainFormTests
{
    [Fact]
    public void MainForm_ConstructsWithoutThrowing()
    {
        // Regression: the π(n) table used to throw "No room is available to display rows" here,
        // which killed the application before its window appeared.
        using var form = new MainForm();
        Assert.Contains("Weather prediction", form.Text);
    }

    [Fact]
    public void MainForm_WithMissingStartupFile_StillConstructs()
    {
        using var form = new MainForm(Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid() + ".json"));
        Assert.NotNull(form.MainMenuStrip);
    }
}
