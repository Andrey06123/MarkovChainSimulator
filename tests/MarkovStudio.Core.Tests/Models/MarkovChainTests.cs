using MarkovStudio.Examples;
using MarkovStudio.Models;

namespace MarkovStudio.Tests.Models;

public class MarkovChainTests
{
    [Fact]
    public void FirstAddedState_IsAbsorbingAndHasFullInitialProbability()
    {
        var chain = new MarkovChain();
        var state = chain.AddState("A");

        Assert.Equal("A", state.Name);
        Assert.Equal(1, chain.StateCount);
        Assert.Equal(1.0, chain.GetTransitionProbability(0, 0));
        Assert.Equal(1.0, chain.GetInitialProbability(0));
    }

    [Fact]
    public void AddState_GrowsMatrixAndKeepsExistingRowsIntact()
    {
        var chain = ExampleChains.Weather();
        chain.AddState("Snowy");

        Assert.Equal(4, chain.StateCount);
        Assert.Equal(4, chain.GetTransitionMatrix().Size);
        Assert.Equal(new[] { 0.70, 0.20, 0.10, 0.0 }, chain.GetTransitionRow(0));
        Assert.Equal(new[] { 0.0, 0.0, 0.0, 1.0 }, chain.GetTransitionRow(3));
        Assert.Equal(0.0, chain.GetInitialProbability(3));
        Assert.True(chain.GetInitialDistribution().IsValid());
    }

    [Fact]
    public void InsertState_ShiftsRowsAndColumns()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { 0.1, 0.9 }, { 0.6, 0.4 } });
        chain.InsertState(1, "Mid");

        Assert.Equal(new[] { "A", "Mid", "B" }, chain.States.Select(s => s.Name));
        Assert.Equal(new[] { 0.1, 0.0, 0.9 }, chain.GetTransitionRow(0));
        Assert.Equal(new[] { 0.0, 1.0, 0.0 }, chain.GetTransitionRow(1));
        Assert.Equal(new[] { 0.6, 0.0, 0.4 }, chain.GetTransitionRow(2));
    }

    [Fact]
    public void RemoveState_DropsRowAndColumnWithoutRenormalising()
    {
        var chain = ExampleChains.Weather();
        chain.RemoveState(2); // remove Rainy

        Assert.Equal(new[] { "Sunny", "Cloudy" }, chain.States.Select(s => s.Name));
        Assert.Equal(new[] { 0.70, 0.20 }, chain.GetTransitionRow(0));
        // Probability that pointed to Rainy is intentionally lost, not silently redistributed.
        Assert.Equal(0.90, chain.GetTransitionMatrix().RowSum(0), 12);
    }

    [Fact]
    public void GeneratedNames_AreUnique()
    {
        var chain = new MarkovChain();
        chain.AddState("S2");
        var generated = chain.AddState();

        // "S2" (the natural next name) is taken, so the generator must skip to "S3".
        Assert.Equal("S3", generated.Name);
    }

    [Fact]
    public void IndexOf_IsCaseInsensitive()
    {
        var chain = ExampleChains.Weather();
        Assert.Equal(1, chain.IndexOf("cloudy"));
        Assert.Equal(-1, chain.IndexOf("Foggy"));
    }

    [Fact]
    public void GetTransitions_ReturnsOnlyPositiveEntries()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { 1.0, 0.0 }, { 0.5, 0.5 } });
        var transitions = chain.GetTransitions();

        Assert.Equal(3, transitions.Count);
        Assert.Contains(transitions, t => t is { FromIndex: 0, ToIndex: 0, IsSelfLoop: true });
        Assert.DoesNotContain(transitions, t => t is { FromIndex: 0, ToIndex: 1 });
    }

    [Fact]
    public void InvalidValues_AreStoredExactly()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 1.7);
        chain.SetInitialProbability(1, -0.2);

        Assert.Equal(1.7, chain.GetTransitionProbability(0, 0));
        Assert.Equal(-0.2, chain.GetInitialProbability(1));
    }

    [Fact]
    public void GetTransitionMatrix_ReturnsDefensiveCopy()
    {
        var chain = ExampleChains.Weather();
        var copy = chain.GetTransitionMatrix();
        copy[0, 0] = 0.0;

        Assert.Equal(0.70, chain.GetTransitionProbability(0, 0));
    }

    [Fact]
    public void BeginEndUpdate_RaisesSingleMergedNotification()
    {
        var chain = ExampleChains.Weather();
        var events = new List<MarkovChainChangedEventArgs>();
        chain.Changed += (_, e) => events.Add(e);

        chain.BeginUpdate();
        chain.Name = "Renamed";
        chain.SetTransitionProbability(0, 1, 0.25);
        chain.RenameState(0, "Clear");
        Assert.Empty(events);
        chain.EndUpdate();

        var single = Assert.Single(events);
        Assert.True(single.Has(MarkovChainChangeKind.Metadata));
        Assert.True(single.Has(MarkovChainChangeKind.Transitions));
        Assert.True(single.Has(MarkovChainChangeKind.StateDetails));
        Assert.False(single.Has(MarkovChainChangeKind.Structure));
    }

    [Fact]
    public void SettingSameValue_DoesNotRaiseChanged()
    {
        var chain = ExampleChains.Weather();
        int count = 0;
        chain.Changed += (_, _) => count++;

        chain.SetTransitionProbability(0, 0, 0.70);
        chain.RenameState(0, "Sunny");

        Assert.Equal(0, count);
    }

    [Fact]
    public void CopyFrom_PreservesSubscribersAndDeepCopiesData()
    {
        var target = new MarkovChain();
        int notifications = 0;
        target.Changed += (_, _) => notifications++;

        var source = ExampleChains.Weather();
        target.CopyFrom(source);
        source.RenameState(0, "Changed");
        source.SetTransitionProbability(0, 0, 0.0);

        Assert.Equal(1, notifications);
        Assert.Equal("Sunny", target.States[0].Name);
        Assert.Equal(source.States[0].Id, target.States[0].Id);
        Assert.Equal(0.70, target.GetTransitionProbability(0, 0));
    }

    [Fact]
    public void Clear_RemovesEverything()
    {
        var chain = ExampleChains.Weather();
        chain.Clear();

        Assert.Equal(0, chain.StateCount);
        Assert.Equal(MarkovChain.DefaultName, chain.Name);
        Assert.Empty(chain.GetTransitions());
        Assert.Empty(chain.GetInitialDistribution());
    }

    [Fact]
    public void Create_RejectsMismatchedSizes()
    {
        Assert.Throws<ArgumentException>(() =>
            MarkovChain.Create("t", ["A", "B", "C"], new double[,] { { 1, 0 }, { 0, 1 } }));
    }

    [Fact]
    public void EndUpdate_WithoutBegin_Throws()
        => Assert.Throws<InvalidOperationException>(() => new MarkovChain().EndUpdate());
}
