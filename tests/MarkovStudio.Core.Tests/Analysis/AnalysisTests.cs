using MarkovStudio.Analysis;
using MarkovStudio.Data;
using MarkovStudio.Examples;
using MarkovStudio.Models;
using MarkovStudio.Validation;

namespace MarkovStudio.Tests.Analysis;

internal static class Chains
{
    /// <summary>Gambler's ruin on {0,…,4} with fair coin; 0 and 4 absorbing; start at 2.</summary>
    public static MarkovChain GamblersRuin() => MarkovChain.Create("ruin", ["0", "1", "2", "3", "4"], new double[,]
    {
        { 1, 0, 0, 0, 0 },
        { 0.5, 0, 0.5, 0, 0 },
        { 0, 0.5, 0, 0.5, 0 },
        { 0, 0, 0.5, 0, 0.5 },
        { 0, 0, 0, 0, 1 },
    }, [0, 0, 1, 0, 0]);

    /// <summary>A ↔ B flip: irreducible with period 2.</summary>
    public static MarkovChain Flip() => MarkovChain.Create("flip", ["A", "B"], new double[,] { { 0, 1 }, { 1, 0 } }, [1, 0]);

    /// <summary>
    /// T (transient) can go to the closed class {X, Y} (periodic) or to the absorbing state Z.
    /// </summary>
    public static MarkovChain Mixed() => MarkovChain.Create("mixed", ["T", "X", "Y", "Z"], new double[,]
    {
        { 0.2, 0.5, 0, 0.3 },
        { 0, 0, 1, 0 },
        { 0, 1, 0, 0 },
        { 0, 0, 0, 1 },
    }, [1, 0, 0, 0]);
}

public class LinearSolverTests
{
    [Fact]
    public void Solve_SolvesSystemNeedingPivoting()
    {
        // First pivot is 0, so partial pivoting is required.
        var a = new double[,] { { 0, 2, 1 }, { 1, 1, 1 }, { 2, 1, 0 } };
        var x = LinearSolver.Solve(a, [5, 4, 4])!;
        Assert.Equal(1, x[0], 12);
        Assert.Equal(2, x[1], 12);
        Assert.Equal(1, x[2], 12);
    }

    [Fact]
    public void Solve_ReturnsNullForSingularMatrix()
        => Assert.Null(LinearSolver.Solve(new double[,] { { 1, 2 }, { 2, 4 } }, [1, 2]));

    [Fact]
    public void Invert_GivesInverse()
    {
        var inverse = LinearSolver.Invert(new double[,] { { 4, 7 }, { 2, 6 } })!;
        Assert.Equal(0.6, inverse[0, 0], 12);
        Assert.Equal(-0.7, inverse[0, 1], 12);
        Assert.Equal(-0.2, inverse[1, 0], 12);
        Assert.Equal(0.4, inverse[1, 1], 12);
    }
}

public class StateClassifierTests
{
    [Fact]
    public void Weather_IsIrreducibleAndAperiodic()
    {
        var classification = StateClassifier.Classify(ExampleChains.Weather().GetTransitionMatrix());
        var single = Assert.Single(classification.Classes);
        Assert.True(classification.IsIrreducible);
        Assert.True(single.IsRecurrent);
        Assert.Equal(1, single.Period);
        Assert.Empty(classification.TransientStates);
    }

    [Fact]
    public void GamblersRuin_HasTwoAbsorbingAndOneTransientClass()
    {
        var classification = StateClassifier.Classify(Chains.GamblersRuin().GetTransitionMatrix());

        Assert.Equal(3, classification.Classes.Count);
        Assert.Equal(new[] { 0, 4 }, classification.AbsorbingStates);
        Assert.Equal(new[] { 1, 2, 3 }, classification.TransientStates);
        var transientClass = classification.ClassOf(2);
        Assert.True(transientClass.IsTransient);
        Assert.Equal(2, transientClass.Period); // 1 → 2 → 1 cycles have even length
    }

    [Fact]
    public void Flip_HasPeriodTwo()
    {
        var classification = StateClassifier.Classify(Chains.Flip().GetTransitionMatrix());
        Assert.Equal(2, Assert.Single(classification.Classes).Period);
        Assert.False(classification.RecurrentClassesAperiodic);
    }

    [Fact]
    public void Mixed_SeparatesTransientRecurrentAndAbsorbing()
    {
        var classification = StateClassifier.Classify(Chains.Mixed().GetTransitionMatrix());

        Assert.Equal(new[] { 0 }, classification.TransientStates);
        Assert.Equal(new[] { 3 }, classification.AbsorbingStates);
        var xy = classification.ClassOf(1);
        Assert.Equal(new[] { 1, 2 }, xy.States);
        Assert.True(xy.IsRecurrent);
        Assert.False(xy.IsAbsorbing);
        Assert.Equal(2, xy.Period);
        Assert.Equal(1, classification.ClassOf(0).Period); // T has a self-loop
    }

    [Fact]
    public void StateWithoutCycle_HasPeriodZero()
    {
        var chain = MarkovChain.Create("t", ["A", "B"], new double[,] { { 0, 1 }, { 0, 1 } }, [1, 0]);
        var classification = StateClassifier.Classify(chain.GetTransitionMatrix());
        Assert.Equal(0, classification.ClassOf(0).Period);
    }

    [Fact]
    public void LongChain_DoesNotOverflowTheStack()
    {
        // 3000 states in a line: i → i+1, last absorbing.
        int n = 3000;
        var p = new double[n, n];
        for (int i = 0; i < n - 1; i++) p[i, i + 1] = 1;
        p[n - 1, n - 1] = 1;
        var classification = StateClassifier.Classify(TransitionMatrix.FromArray(p));
        Assert.Equal(n, classification.Classes.Count);
        Assert.Equal(new[] { n - 1 }, classification.AbsorbingStates);
    }
}

public class StationaryDistributionTests
{
    [Fact]
    public void Weather_MatchesHandSolution()
    {
        var analyzer = new MarkovChainAnalyzer(ExampleChains.Weather());
        var result = analyzer.Stationary;

        Assert.True(result.IsUnique);
        Assert.Equal(27.0 / 58, result.Unique![0], 13);
        Assert.Equal(19.0 / 58, result.Unique[1], 13);
        Assert.Equal(12.0 / 58, result.Unique[2], 13);
        Assert.True(result.PerClass[0].Residual < 1e-15);
        Assert.True(result.IterationConverged);
        Assert.True(result.LimitFromInitial!.TotalVariationDistance(result.Unique) < 1e-12);
    }

    [Fact]
    public void Flip_HasUniqueStationaryButNoLimit()
    {
        var result = new MarkovChainAnalyzer(Chains.Flip()).Stationary;
        Assert.Equal(new[] { 0.5, 0.5 }, result.Unique!.Select(p => Math.Round(p, 14)));
        Assert.False(result.IterationConverged);
        Assert.Null(result.LimitFromInitial);
    }

    [Fact]
    public void GamblersRuin_HasOneStationaryPerAbsorbingState()
    {
        var result = new MarkovChainAnalyzer(Chains.GamblersRuin()).Stationary;

        Assert.False(result.IsUnique);
        Assert.Equal(2, result.PerClass.Count);
        Assert.Equal(new[] { 1.0, 0, 0, 0, 0 }, result.PerClass[0].Distribution!);
        Assert.Equal(new[] { 0, 0, 0, 0, 1.0 }, result.PerClass[1].Distribution!);

        // Starting at 2, the limit splits 50/50 between the two absorbing states.
        Assert.True(result.IterationConverged);
        Assert.Equal(0.5, result.LimitFromInitial![0], 10);
        Assert.Equal(0.5, result.LimitFromInitial[4], 10);
    }

    [Fact]
    public void TransientStatesGetZero()
    {
        var result = new MarkovChainAnalyzer(Chains.Mixed()).Stationary;
        Assert.All(result.PerClass, c => Assert.Equal(0, c.Distribution![0]));
        var xy = result.PerClass.Single(c => c.Class.States.Count == 2).Distribution!;
        Assert.Equal(0.5, xy[1], 13);
        Assert.Equal(0.5, xy[2], 13);
    }
}

public class AbsorptionTests
{
    [Fact]
    public void GamblersRuin_MatchesClosedForm()
    {
        var result = new MarkovChainAnalyzer(Chains.GamblersRuin()).Absorption;

        Assert.Equal(new[] { 1, 2, 3 }, result.TransientStates);
        Assert.Equal(2, result.RecurrentClasses.Count);
        for (int row = 0; row < 3; row++)
        {
            int i = result.TransientStates[row];
            Assert.Equal(1 - i / 4.0, result.AbsorptionProbabilities[row, 0], 12); // ruin
            Assert.Equal(i / 4.0, result.AbsorptionProbabilities[row, 1], 12);     // reach 4
            Assert.Equal(i * (4 - i), result.ExpectedStepsToAbsorption[row], 12);
        }

        // N for the symmetric walk on {1,2,3}: [[1.5,1,0.5],[1,2,1],[0.5,1,1.5]]
        Assert.Equal(1.5, result.FundamentalMatrix[0, 0], 12);
        Assert.Equal(2.0, result.FundamentalMatrix[1, 1], 12);
        Assert.Equal(0.5, result.FundamentalMatrix[0, 2], 12);

        // Var of duration from 2: t = (3,4,3) ⇒ (2N − I)t − t² = 8
        Assert.Equal(8, result.VarianceOfSteps[1], 10);
    }

    [Fact]
    public void Mixed_AbsorbsIntoClassesNotJustStates()
    {
        var result = new MarkovChainAnalyzer(Chains.Mixed()).Absorption;
        var row = 0; // T
        int xy = result.RecurrentClasses.ToList().FindIndex(c => c.States.Count == 2);
        int z = 1 - xy;

        // From T: stay 0.2, go to {X,Y} 0.5, go to Z 0.3 ⇒ P(XY) = 0.5 / 0.8, P(Z) = 0.3 / 0.8, E[T] = 1 / 0.8
        Assert.Equal(0.625, result.AbsorptionProbabilities[row, xy], 12);
        Assert.Equal(0.375, result.AbsorptionProbabilities[row, z], 12);
        Assert.Equal(1.25, result.ExpectedStepsToAbsorption[row], 12);
    }

    [Fact]
    public void IrreducibleChain_HasNoTransientStates()
        => Assert.False(new MarkovChainAnalyzer(ExampleChains.Weather()).Absorption.HasTransientStates);
}

public class HittingTimeTests
{
    [Fact]
    public void Weather_ExpectedStepsToRainy()
    {
        var result = new MarkovChainAnalyzer(ExampleChains.Weather()).HittingTimes([2]);

        Assert.All(result.HitProbability, h => Assert.Equal(1, h, 12));
        Assert.Equal(20.0 / 3, result.ExpectedSteps[0], 12);
        Assert.Equal(5, result.ExpectedSteps[1], 12);
        Assert.Equal(0, result.ExpectedSteps[2]);

        // Kac: mean return time = 1 / π(Rainy) = 58 / 12
        Assert.Equal(58.0 / 12, result.MeanReturnTime!.Value, 12);
        Assert.Equal(1, result.ReturnProbability!.Value, 12);
    }

    [Fact]
    public void GamblersRuin_HittingFourIsUncertain()
    {
        var result = new MarkovChainAnalyzer(Chains.GamblersRuin()).HittingTimes([4]);

        Assert.Equal(0, result.HitProbability[0]);          // ruined: can never reach 4
        Assert.Equal(0.5, result.HitProbability[2], 12);
        Assert.True(double.IsPositiveInfinity(result.ExpectedSteps[2]));
        Assert.Equal(1, result.ReturnProbability);          // 4 is absorbing: returns immediately
        Assert.Equal(1, result.MeanReturnTime);
    }

    [Fact]
    public void TransientState_HasReturnProbabilityBelowOne()
    {
        var result = new MarkovChainAnalyzer(Chains.GamblersRuin()).HittingTimes([2]);
        // From 2 you return iff the next step (to 1 or 3) does not get absorbed first: 1/2·1/2 + 1/2·1/2 = 0.5
        Assert.Equal(0.5, result.ReturnProbability!.Value, 12);
        Assert.True(double.IsPositiveInfinity(result.MeanReturnTime!.Value));
    }

    [Fact]
    public void TargetSet_EitherStateCounts()
    {
        var result = new MarkovChainAnalyzer(Chains.GamblersRuin()).HittingTimes([0, 4]);
        Assert.Equal(4, result.ExpectedSteps[2], 12);   // classic i(N − i)
        Assert.Null(result.MeanReturnTime);
    }

    [Fact]
    public void Rejects_EmptyOrInvalidTargets()
    {
        var analyzer = new MarkovChainAnalyzer(ExampleChains.Weather());
        Assert.Throws<ArgumentException>(() => analyzer.HittingTimes([]));
        Assert.Throws<ArgumentOutOfRangeException>(() => analyzer.HittingTimes([7]));
    }
}

public class NStepTests
{
    [Fact]
    public void NStep_ReturnsPowerAndDistribution()
    {
        var result = new MarkovChainAnalyzer(ExampleChains.Weather()).NStep(2);
        Assert.Equal(0.57, result.Power[0, 0], 12);
        Assert.Equal(0.16, result.Distribution[2], 12);
    }

    [Fact]
    public void VisitWithin_IsMonotoneAndMatchesFirstStep()
    {
        var analyzer = new MarkovChainAnalyzer(ExampleChains.Weather());

        Assert.Equal(0, analyzer.ProbabilityOfVisitWithin(0, 2)[0]);
        Assert.Equal(1, analyzer.ProbabilityOfVisitWithin(0, 2)[2]);
        Assert.Equal(0.1, analyzer.ProbabilityOfVisitWithin(1, 2)[0], 12);
        // Within 2 steps from Sunny: 0.1 + 0.7·0.1 + 0.2·0.3 = 0.23
        Assert.Equal(0.23, analyzer.ProbabilityOfVisitWithin(2, 2)[0], 12);
        Assert.True(analyzer.ProbabilityOfVisitWithin(50, 2)[0] > 0.999);
    }

    [Fact]
    public void Analyzer_RejectsInvalidChain()
    {
        var chain = ExampleChains.Weather();
        chain.SetTransitionProbability(0, 0, 0.1);
        Assert.Throws<MarkovChainValidationException>(() => new MarkovChainAnalyzer(chain));
    }
}
