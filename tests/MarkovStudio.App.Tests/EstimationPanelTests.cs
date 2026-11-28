using MarkovStudio.UI.Estimation;

namespace MarkovStudio.App.Tests;

public class EstimationPanelTests
{
    [Fact]
    public void SequenceMode_EstimatesFromExampleAndRenders()
    {
        var panel = new EstimationPanel();
        RenderHelper.RenderHosted(panel, new Size(1150, 650), "estimation-sequences.png", root =>
        {
            var estimation = (EstimationPanel)root;
            Assert.NotNull(estimation.Result);
            Assert.Equal(3, estimation.Result!.Chain.StateCount);
            Assert.True(estimation.Result.Validation.IsValid);
            Assert.Equal(16, estimation.Result.TotalTransitions); // sequences of 7, 6 and 6 states: 6 + 5 + 5
        });
    }

    [Fact]
    public void CountsMode_NormalisesRows()
    {
        var panel = new EstimationPanel();
        RenderHelper.RenderHosted(panel, new Size(1150, 650), "estimation-counts.png", root =>
        {
            var estimation = (EstimationPanel)root;
            estimation.SequenceMode = false;
            Assert.Equal(0.7, estimation.Result!.Chain.GetTransitionProbability(0, 0), 12);
            Assert.Equal(0.3, estimation.Result.Chain.GetTransitionProbability(1, 0), 12);
        });
    }

    [Fact]
    public void InvalidInput_ClearsResultAndExplains()
    {
        var panel = new EstimationPanel();
        RenderHelper.RenderHosted(panel, new Size(1000, 600), "estimation-error.png", root =>
        {
            var estimation = (EstimationPanel)root;
            estimation.SequenceMode = false;
            estimation.InputText = ",A,B\nA,3,x\nB,1,1\n";
            Assert.Null(estimation.Result);
        });
    }

    [Fact]
    public void Dialog_ConstructsWithCreateEnabledForExample()
    {
        using var dialog = new EstimateFromDataForm();
        Assert.NotNull(dialog.EstimatedChain);
        Assert.True(dialog.IsValid);
    }
}
