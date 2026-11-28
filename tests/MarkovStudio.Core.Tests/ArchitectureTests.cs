using MarkovStudio.Models;

namespace MarkovStudio.Tests;

/// <summary>Guards the rule that the mathematical core must stay UI- and drawing-independent.</summary>
public class ArchitectureTests
{
    [Theory]
    [InlineData("System.Windows.Forms")]
    [InlineData("System.Drawing")]
    [InlineData("System.Drawing.Common")]
    [InlineData("System.Drawing.Primitives")]
    public void CoreAssembly_DoesNotReferenceUiOrDrawing(string forbiddenAssembly)
    {
        var references = typeof(MarkovChain).Assembly.GetReferencedAssemblies().Select(a => a.Name);
        Assert.DoesNotContain(forbiddenAssembly, references);
    }
}
