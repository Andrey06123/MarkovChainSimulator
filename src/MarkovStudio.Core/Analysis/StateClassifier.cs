using MarkovStudio.Data;

namespace MarkovStudio.Analysis;

/// <summary>A communicating class: a maximal set of states that can all reach each other.</summary>
/// <param name="Id">0-based class number (classes are ordered by their smallest state index).</param>
/// <param name="States">State indices in ascending order.</param>
/// <param name="IsClosed">True when no transition leaves the class.</param>
/// <param name="Period">
/// gcd of the lengths of all cycles inside the class; 1 = aperiodic. 0 when the class contains no
/// cycle at all (a single state without a self-loop, which the chain can only pass through once).
/// </param>
public sealed record CommunicatingClass(int Id, IReadOnlyList<int> States, bool IsClosed, int Period)
{
    /// <summary>
    /// In a finite chain a class is recurrent exactly when it is closed: the chain can never leave it,
    /// so it keeps returning to every state of it with probability 1.
    /// </summary>
    public bool IsRecurrent => IsClosed;

    /// <summary>A non-closed class: with probability 1 the chain eventually leaves it for good.</summary>
    public bool IsTransient => !IsClosed;

    /// <summary>A closed class with a single state, i.e. an absorbing state.</summary>
    public bool IsAbsorbing => IsClosed && States.Count == 1;
}

/// <summary>The class structure of a chain.</summary>
public sealed class StateClassification
{
    private readonly int[] _classOf;

    internal StateClassification(IReadOnlyList<CommunicatingClass> classes, int stateCount)
    {
        Classes = classes;
        _classOf = new int[stateCount];
        foreach (var c in classes)
            foreach (int s in c.States)
                _classOf[s] = c.Id;
    }

    /// <summary>All communicating classes, ordered by smallest state index.</summary>
    public IReadOnlyList<CommunicatingClass> Classes { get; }

    /// <summary>The class containing state <paramref name="state"/>.</summary>
    public CommunicatingClass ClassOf(int state) => Classes[_classOf[state]];

    /// <summary>Closed (= recurrent) classes.</summary>
    public IEnumerable<CommunicatingClass> RecurrentClasses => Classes.Where(c => c.IsRecurrent);

    /// <summary>Indices of transient states in ascending order.</summary>
    public IReadOnlyList<int> TransientStates => Classes.Where(c => c.IsTransient).SelectMany(c => c.States).Order().ToList();

    /// <summary>Indices of absorbing states.</summary>
    public IReadOnlyList<int> AbsorbingStates => Classes.Where(c => c.IsAbsorbing).Select(c => c.States[0]).ToList();

    /// <summary>True when the whole chain is a single communicating class.</summary>
    public bool IsIrreducible => Classes.Count == 1;

    /// <summary>True when every recurrent class has period 1.</summary>
    public bool RecurrentClassesAperiodic => RecurrentClasses.All(c => c.Period == 1);

    /// <summary>True when <paramref name="state"/> belongs to a closed class.</summary>
    public bool IsRecurrent(int state) => ClassOf(state).IsRecurrent;

    /// <summary>True when <paramref name="state"/> belongs to a class the chain eventually leaves.</summary>
    public bool IsTransient(int state) => ClassOf(state).IsTransient;
}

/// <summary>
/// Classifies states using the transition graph (an edge i → j exists when P[i, j] &gt; 0).
/// </summary>
/// <remarks>
/// <list type="number">
///   <item><description>Communicating classes are the strongly connected components of the graph
///   (Tarjan's algorithm, O(k²) on a dense k × k matrix).</description></item>
///   <item><description>A class is closed when no edge leaves it. For finite chains closed ⇔ recurrent,
///   and every other class is transient.</description></item>
///   <item><description>The period d of a class: do a BFS from any state r of the class (inside the class)
///   giving levels ℓ; then d = gcd over all edges u → v in the class of ℓ(u) + 1 − ℓ(v).</description></item>
/// </list>
/// </remarks>
public static class StateClassifier
{
    /// <summary>Finds the communicating classes of <paramref name="matrix"/> and classifies them.</summary>
    public static StateClassification Classify(TransitionMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        int n = matrix.Size;
        var adjacency = BuildAdjacency(matrix);
        var components = StronglyConnectedComponents(adjacency);

        var ordered = components.Select(c => c.Order().ToArray()).OrderBy(c => c[0]).ToList();
        var componentOf = new int[n];
        for (int id = 0; id < ordered.Count; id++)
            foreach (int s in ordered[id]) componentOf[s] = id;

        var classes = new List<CommunicatingClass>(ordered.Count);
        for (int id = 0; id < ordered.Count; id++)
        {
            int[] states = ordered[id];
            bool closed = states.All(u => adjacency[u].All(v => componentOf[v] == id));
            classes.Add(new CommunicatingClass(id, states, closed, Period(states, adjacency, componentOf, id)));
        }
        return new StateClassification(classes, n);
    }

    /// <summary>Outgoing neighbours of each state (positive transition probability).</summary>
    internal static List<int>[] BuildAdjacency(TransitionMatrix matrix)
    {
        int n = matrix.Size;
        var adjacency = new List<int>[n];
        for (int i = 0; i < n; i++)
        {
            adjacency[i] = [];
            for (int j = 0; j < n; j++)
                if (matrix[i, j] > 0) adjacency[i].Add(j);
        }
        return adjacency;
    }

    /// <summary>States from which at least one of <paramref name="targets"/> is reachable (targets included).</summary>
    internal static bool[] CanReach(List<int>[] adjacency, IEnumerable<int> targets)
    {
        int n = adjacency.Length;
        var reverse = new List<int>[n];
        for (int i = 0; i < n; i++) reverse[i] = [];
        for (int u = 0; u < n; u++)
            foreach (int v in adjacency[u]) reverse[v].Add(u);

        var reached = new bool[n];
        var queue = new Queue<int>();
        foreach (int t in targets)
            if (!reached[t]) { reached[t] = true; queue.Enqueue(t); }

        while (queue.Count > 0)
            foreach (int u in reverse[queue.Dequeue()])
                if (!reached[u]) { reached[u] = true; queue.Enqueue(u); }
        return reached;
    }

    private static int Period(int[] states, List<int>[] adjacency, int[] componentOf, int id)
    {
        var level = new Dictionary<int, int> { [states[0]] = 0 };
        var queue = new Queue<int>([states[0]]);
        while (queue.Count > 0)
        {
            int u = queue.Dequeue();
            foreach (int v in adjacency[u])
                if (componentOf[v] == id && level.TryAdd(v, level[u] + 1))
                    queue.Enqueue(v);
        }

        int period = 0;
        foreach (int u in states)
            foreach (int v in adjacency[u])
                if (componentOf[v] == id)
                    period = Gcd(period, Math.Abs(level[u] + 1 - level[v]));
        return period;
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0) (a, b) = (b, a % b);
        return a;
    }

    /// <summary>Tarjan's algorithm, iterative so deep chains cannot overflow the stack.</summary>
    private static List<List<int>> StronglyConnectedComponents(List<int>[] adjacency)
    {
        int n = adjacency.Length, counter = 0;
        var index = Enumerable.Repeat(-1, n).ToArray();
        var lowLink = new int[n];
        var onStack = new bool[n];
        var stack = new Stack<int>();
        var result = new List<List<int>>();

        for (int root = 0; root < n; root++)
        {
            if (index[root] >= 0) continue;
            var work = new Stack<(int Node, int NextEdge)>();
            work.Push((root, 0));
            index[root] = lowLink[root] = counter++;
            stack.Push(root);
            onStack[root] = true;

            while (work.Count > 0)
            {
                var (node, edge) = work.Pop();
                if (edge < adjacency[node].Count)
                {
                    work.Push((node, edge + 1));
                    int next = adjacency[node][edge];
                    if (index[next] < 0)
                    {
                        index[next] = lowLink[next] = counter++;
                        stack.Push(next);
                        onStack[next] = true;
                        work.Push((next, 0));
                    }
                    else if (onStack[next])
                    {
                        lowLink[node] = Math.Min(lowLink[node], index[next]);
                    }
                    continue;
                }

                // All edges of node processed.
                if (work.Count > 0)
                {
                    int parent = work.Peek().Node;
                    lowLink[parent] = Math.Min(lowLink[parent], lowLink[node]);
                }

                if (lowLink[node] == index[node])
                {
                    var component = new List<int>();
                    int w;
                    do
                    {
                        w = stack.Pop();
                        onStack[w] = false;
                        component.Add(w);
                    } while (w != node);
                    result.Add(component);
                }
            }
        }
        return result;
    }
}
