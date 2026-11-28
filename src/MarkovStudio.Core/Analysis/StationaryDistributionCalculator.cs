using MarkovStudio.Data;
using MarkovStudio.Models;

namespace MarkovStudio.Analysis;

/// <summary>Stationary distribution of one closed class (zero outside the class).</summary>
/// <param name="Class">The recurrent class.</param>
/// <param name="Distribution">π with πP = π, Σπ = 1, supported on the class; null if the solve failed.</param>
/// <param name="Residual">max |(πP − π)ᵢ|, a direct check of the solution.</param>
public sealed record ClassStationaryDistribution(CommunicatingClass Class, ProbabilityDistribution? Distribution, double Residual);

/// <summary>Outcome of the stationary analysis.</summary>
/// <param name="PerClass">One stationary distribution per recurrent class.</param>
/// <param name="Unique">The unique stationary distribution when there is exactly one recurrent class; otherwise null.</param>
/// <param name="LimitFromInitial">lim π(n) from the chain's π(0) if the iteration converged; otherwise null.</param>
/// <param name="IterationsUsed">Number of steps the convergence check ran.</param>
/// <param name="IterationConverged">Whether π(n) stopped changing (Δ ≤ tolerance) within the iteration budget.</param>
public sealed record StationaryResult(
    IReadOnlyList<ClassStationaryDistribution> PerClass,
    ProbabilityDistribution? Unique,
    ProbabilityDistribution? LimitFromInitial,
    int IterationsUsed,
    bool IterationConverged)
{
    /// <summary>Exactly one recurrent class ⇔ the stationary distribution is unique.</summary>
    public bool IsUnique => Unique is not null;
}

/// <summary>
/// Computes stationary distributions π with π = πP and Σπ = 1.
/// </summary>
/// <remarks>
/// <para><b>Theory.</b> Every finite chain has at least one stationary distribution. Each recurrent
/// (closed) class C supports exactly one, π_C; every stationary distribution is a convex combination
/// of these. Hence π is unique iff there is exactly one recurrent class (transient states always get 0).</para>
/// <para><b>Direct method.</b> For a closed class, P restricted to C is itself stochastic and irreducible.
/// π_C solves (P_C − I)ᵀ πᵀ = 0, a singular system of rank |C| − 1; replacing one equation with Σπ = 1
/// makes it non-singular. It is solved by Gaussian elimination and verified by the residual ‖πP − π‖∞.</para>
/// <para><b>Iterative check.</b> Independently, π(n+1) = π(n)P is iterated from the user's π(0). It converges
/// (to a stationary distribution) when the recurrent classes are aperiodic; for periodic chains it
/// oscillates forever, which is reported rather than hidden.</para>
/// </remarks>
public static class StationaryDistributionCalculator
{
    /// <summary>Step budget for the iterative convergence check.</summary>
    public const int DefaultMaxIterations = 100_000;

    /// <summary>The iteration stops when one step changes π by at most this (total variation).</summary>
    public const double DefaultIterationTolerance = 1e-13;

    /// <summary>Computes the stationary distribution of every recurrent class and runs the iterative check.</summary>
    public static StationaryResult Compute(TransitionMatrix matrix, ProbabilityDistribution initial, StateClassification classification,
        int maxIterations = DefaultMaxIterations, double iterationTolerance = DefaultIterationTolerance)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(classification);

        var perClass = classification.RecurrentClasses.Select(c => ForClass(matrix, c)).ToList();
        var unique = perClass.Count == 1 ? perClass[0].Distribution : null;

        // Iterative check from π(0).
        var current = initial;
        int iterations = 0;
        bool converged = false;
        while (iterations < maxIterations)
        {
            var next = MatrixOperations.Multiply(current, matrix);
            iterations++;
            double change = next.TotalVariationDistance(current);
            current = next;
            if (change <= iterationTolerance)
            {
                converged = true;
                break;
            }
        }

        return new StationaryResult(perClass, unique, converged ? current : null, iterations, converged);
    }

    /// <summary>Solves for the stationary distribution supported on one closed class.</summary>
    public static ClassStationaryDistribution ForClass(TransitionMatrix matrix, CommunicatingClass recurrentClass)
    {
        var states = recurrentClass.States;
        int k = states.Count;

        // A = (P_C − I)ᵀ with its last row replaced by ones; b = (0, …, 0, 1).
        var a = new double[k, k];
        for (int r = 0; r < k; r++)
            for (int c = 0; c < k; c++)
                a[r, c] = matrix[states[c], states[r]] - (r == c ? 1 : 0);
        for (int c = 0; c < k; c++) a[k - 1, c] = 1;
        var b = new double[k];
        b[k - 1] = 1;

        var solution = LinearSolver.Solve(a, b);
        if (solution is null)
            return new ClassStationaryDistribution(recurrentClass, null, double.NaN);

        var full = new double[matrix.Size];
        for (int i = 0; i < k; i++)
            full[states[i]] = Math.Abs(solution[i]) < 1e-15 ? 0 : solution[i]; // tidy −0 / 1e-17 noise
        var pi = new ProbabilityDistribution(full);
        return new ClassStationaryDistribution(recurrentClass, pi, Residual(pi, matrix));
    }

    /// <summary>max |(πP − π)ᵢ|.</summary>
    public static double Residual(ProbabilityDistribution pi, TransitionMatrix matrix)
    {
        var next = MatrixOperations.Multiply(pi, matrix);
        return Enumerable.Range(0, pi.Count).Max(i => Math.Abs(next[i] - pi[i]));
    }
}
