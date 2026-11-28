using MarkovStudio.Data;

namespace MarkovStudio.Models;

/// <summary>
/// A discrete-time, finite-state Markov chain: a set of states, a transition matrix P and an
/// initial distribution π(0). This is the single source of truth of the application.
/// </summary>
/// <remarks>
/// <para>
/// All mutation goes through this class so that the states list, the matrix dimensions and the
/// initial distribution are always kept consistent with each other (same number of states, same
/// order), and so that every change raises <see cref="Changed"/>. Views (editor grid, graph,
/// simulation) never keep their own editable copy of the probabilities; they re-read from here.
/// </para>
/// <para>
/// The chain may temporarily hold mathematically invalid data (e.g. a row summing to 0.9) while the
/// user edits it. Use the validator before running simulations or analysis.
/// </para>
/// </remarks>
public sealed class MarkovChain
{
    /// <summary>Default name given to new chains.</summary>
    public const string DefaultName = "Untitled chain";

    /// <summary>
    /// Comparer used everywhere state names are compared. Names are case-insensitive so that
    /// "Sunny" and "sunny" count as duplicates — they would be indistinguishable to a reader.
    /// </summary>
    public static readonly StringComparer StateNameComparer = StringComparer.OrdinalIgnoreCase;

    private readonly List<State> _states = [];
    private readonly TransitionMatrix _matrix = new(0);
    private readonly List<double> _initialProbabilities = [];

    private string _name;
    private string _description;

    private int _updateDepth;
    private MarkovChainChangeKind _pendingChanges;

    /// <summary>Creates an empty chain with no states.</summary>
    public MarkovChain(string name = DefaultName, string? description = null)
    {
        _name = name ?? throw new ArgumentNullException(nameof(name));
        _description = description ?? string.Empty;
    }

    /// <summary>
    /// Raised after any modification. While inside <see cref="BeginUpdate"/>/<see cref="EndUpdate"/>
    /// notifications are merged and raised once at the end.
    /// </summary>
    public event EventHandler<MarkovChainChangedEventArgs>? Changed;

    // ------------------------------------------------------------------ metadata

    /// <summary>Human-readable name of the chain, e.g. "Weather prediction".</summary>
    public string Name
    {
        get => _name;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (_name == value) return;
            _name = value;
            OnChanged(MarkovChainChangeKind.Metadata);
        }
    }

    /// <summary>Free-text description of what the chain models.</summary>
    public string Description
    {
        get => _description;
        set
        {
            value ??= string.Empty;
            if (_description == value) return;
            _description = value;
            OnChanged(MarkovChainChangeKind.Metadata);
        }
    }

    // ------------------------------------------------------------------ states

    /// <summary>The states, in matrix order (index i ↔ row i and column i of P).</summary>
    public IReadOnlyList<State> States => _states;

    /// <summary>Number of states n; P is n × n and π(0) has n entries.</summary>
    public int StateCount => _states.Count;

    /// <summary>
    /// Appends a new state. The matrix grows by one row and one column and π(0) by one entry.
    /// </summary>
    /// <remarks>
    /// To keep the chain valid after the operation, the new state's row is initialised as a
    /// self-loop (P[new, new] = 1) — i.e. a valid absorbing state — and its column is 0 for all
    /// existing states. Its initial probability is 0, unless it is the very first state, in which
    /// case it receives probability 1.
    /// </remarks>
    /// <param name="name">State name; when null a unique name such as "S3" is generated.</param>
    /// <param name="description">Optional description.</param>
    /// <returns>The created state.</returns>
    public State AddState(string? name = null, string? description = null)
        => InsertState(StateCount, name, description);

    /// <summary>Inserts a new state at <paramref name="index"/>; see <see cref="AddState"/> for defaults.</summary>
    public State InsertState(int index, string? name = null, string? description = null)
    {
        if (index < 0 || index > StateCount)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Index must be between 0 and {StateCount}.");

        var state = new State(name ?? GenerateUniqueStateName(), description);
        bool isFirstState = StateCount == 0;

        _states.Insert(index, state);
        _matrix.InsertState(index);
        _matrix[index, index] = 1.0;
        _initialProbabilities.Insert(index, isFirstState ? 1.0 : 0.0);

        OnChanged(MarkovChainChangeKind.Structure | MarkovChainChangeKind.Transitions | MarkovChainChangeKind.InitialDistribution);
        return state;
    }

    /// <summary>Removes the state at <paramref name="index"/> together with its row, column and initial probability.</summary>
    /// <remarks>
    /// Probability mass that pointed to the removed state is <b>not</b> redistributed automatically:
    /// affected rows (and possibly π(0)) will no longer sum to 1 and the validator will report them.
    /// </remarks>
    public void RemoveState(int index)
    {
        CheckStateIndex(index);
        _states.RemoveAt(index);
        _matrix.RemoveState(index);
        _initialProbabilities.RemoveAt(index);
        OnChanged(MarkovChainChangeKind.Structure | MarkovChainChangeKind.Transitions | MarkovChainChangeKind.InitialDistribution);
    }

    /// <summary>Renames the state at <paramref name="index"/>. Empty or duplicate names are reported by validation.</summary>
    public void RenameState(int index, string newName)
    {
        CheckStateIndex(index);
        ArgumentNullException.ThrowIfNull(newName);
        if (_states[index].Name == newName) return;
        _states[index].Name = newName;
        OnChanged(MarkovChainChangeKind.StateDetails);
    }

    /// <summary>Changes the description of the state at <paramref name="index"/>.</summary>
    public void SetStateDescription(int index, string? description)
    {
        CheckStateIndex(index);
        description ??= string.Empty;
        if (_states[index].Description == description) return;
        _states[index].Description = description;
        OnChanged(MarkovChainChangeKind.StateDetails);
    }

    /// <summary>Index of the state named <paramref name="name"/> (case-insensitive), or -1.</summary>
    public int IndexOf(string name)
        => _states.FindIndex(s => StateNameComparer.Equals(s.Name, name));

    /// <summary>Index of the state with identifier <paramref name="id"/>, or -1.</summary>
    public int IndexOf(Guid id) => _states.FindIndex(s => s.Id == id);

    // ------------------------------------------------------------------ transitions

    /// <summary>Returns P[<paramref name="from"/>, <paramref name="to"/>].</summary>
    public double GetTransitionProbability(int from, int to) => _matrix[from, to];

    /// <summary>Sets P[<paramref name="from"/>, <paramref name="to"/>]. The value is stored exactly as given.</summary>
    public void SetTransitionProbability(int from, int to, double probability)
    {
        if (_matrix[from, to].Equals(probability)) return;   // Equals treats NaN == NaN
        _matrix[from, to] = probability;
        OnChanged(MarkovChainChangeKind.Transitions);
    }

    /// <summary>Returns a copy of row <paramref name="from"/> of P.</summary>
    public double[] GetTransitionRow(int from) => _matrix.GetRow(from);

    /// <summary>
    /// Returns a <b>copy</b> of the transition matrix for use by calculations. Changing the copy
    /// does not affect the chain.
    /// </summary>
    public TransitionMatrix GetTransitionMatrix() => _matrix.Clone();

    /// <summary>Replaces the whole transition matrix. Its size must equal <see cref="StateCount"/>.</summary>
    public void SetTransitionMatrix(TransitionMatrix matrix)
    {
        ArgumentNullException.ThrowIfNull(matrix);
        if (matrix.Size != StateCount)
            throw new ArgumentException($"Matrix size {matrix.Size} does not match the number of states ({StateCount}).", nameof(matrix));

        for (int i = 0; i < StateCount; i++)
            for (int j = 0; j < StateCount; j++)
                _matrix[i, j] = matrix[i, j];
        OnChanged(MarkovChainChangeKind.Transitions);
    }

    /// <summary>
    /// Enumerates all transitions with a strictly positive probability, generated from the
    /// current matrix (row by row). Non-finite values are skipped because they cannot be drawn.
    /// </summary>
    public IReadOnlyList<Transition> GetTransitions()
    {
        var transitions = new List<Transition>();
        for (int i = 0; i < StateCount; i++)
        {
            for (int j = 0; j < StateCount; j++)
            {
                double p = _matrix[i, j];
                if (double.IsFinite(p) && p > 0)
                    transitions.Add(new Transition(_states[i], _states[j], i, j, p));
            }
        }
        return transitions;
    }

    // ------------------------------------------------------------------ initial distribution

    /// <summary>Returns π(0)[<paramref name="index"/>].</summary>
    public double GetInitialProbability(int index)
    {
        CheckStateIndex(index);
        return _initialProbabilities[index];
    }

    /// <summary>Sets π(0)[<paramref name="index"/>]. The value is stored exactly as given.</summary>
    public void SetInitialProbability(int index, double probability)
    {
        CheckStateIndex(index);
        if (_initialProbabilities[index].Equals(probability)) return;
        _initialProbabilities[index] = probability;
        OnChanged(MarkovChainChangeKind.InitialDistribution);
    }

    /// <summary>Returns an immutable snapshot of π(0).</summary>
    public ProbabilityDistribution GetInitialDistribution() => new(_initialProbabilities);

    /// <summary>Replaces π(0). The number of entries must equal <see cref="StateCount"/>.</summary>
    public void SetInitialDistribution(IEnumerable<double> probabilities)
    {
        ArgumentNullException.ThrowIfNull(probabilities);
        double[] values = probabilities.ToArray();
        if (values.Length != StateCount)
            throw new ArgumentException($"Expected {StateCount} initial probabilities but got {values.Length}.", nameof(probabilities));

        _initialProbabilities.Clear();
        _initialProbabilities.AddRange(values);
        OnChanged(MarkovChainChangeKind.InitialDistribution);
    }

    // ------------------------------------------------------------------ whole-chain operations

    /// <summary>
    /// Builds a chain from state names, a matrix and an optional initial distribution
    /// (defaults to uniform). Values are taken as given; validate the result before use.
    /// </summary>
    public static MarkovChain Create(
        string name,
        IReadOnlyList<string> stateNames,
        double[,] transitionMatrix,
        IReadOnlyList<double>? initialDistribution = null,
        string? description = null)
    {
        ArgumentNullException.ThrowIfNull(stateNames);
        ArgumentNullException.ThrowIfNull(transitionMatrix);

        var matrix = TransitionMatrix.FromArray(transitionMatrix);
        if (matrix.Size != stateNames.Count)
            throw new ArgumentException($"Matrix is {matrix.Size}×{matrix.Size} but {stateNames.Count} state names were given.", nameof(transitionMatrix));

        var chain = new MarkovChain(name, description);
        foreach (string stateName in stateNames)
            chain.AddState(stateName);

        chain.SetTransitionMatrix(matrix);
        if (stateNames.Count > 0)
            chain.SetInitialDistribution(initialDistribution ?? ProbabilityDistribution.Uniform(stateNames.Count));
        return chain;
    }

    /// <summary>Removes all states and resets the name and description.</summary>
    public void Clear()
    {
        bool hadStates = StateCount > 0;
        _states.Clear();
        _matrix.Reset(0);
        _initialProbabilities.Clear();
        _name = DefaultName;
        _description = string.Empty;
        OnChanged(hadStates ? MarkovChainChangeKind.All : MarkovChainChangeKind.Metadata);
    }

    /// <summary>
    /// Replaces this chain's entire contents with a deep copy of <paramref name="source"/>.
    /// Subscribers to <see cref="Changed"/> are kept, so views stay attached to the same object
    /// when the user loads a file or an example.
    /// </summary>
    public void CopyFrom(MarkovChain source)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (ReferenceEquals(source, this)) return;

        _states.Clear();
        _states.AddRange(source._states.Select(s => s.Clone()));
        _matrix.Reset(source.StateCount);
        for (int i = 0; i < source.StateCount; i++)
            for (int j = 0; j < source.StateCount; j++)
                _matrix[i, j] = source._matrix[i, j];
        _initialProbabilities.Clear();
        _initialProbabilities.AddRange(source._initialProbabilities);
        _name = source._name;
        _description = source._description;

        OnChanged(MarkovChainChangeKind.All);
    }

    /// <summary>Returns a deep copy (states keep their identifiers; event subscribers are not copied).</summary>
    public MarkovChain Clone()
    {
        var copy = new MarkovChain();
        copy.CopyFrom(this);
        return copy;
    }

    // ------------------------------------------------------------------ change notification

    /// <summary>
    /// Suspends <see cref="Changed"/> notifications until the matching <see cref="EndUpdate"/>.
    /// Calls may be nested.
    /// </summary>
    public void BeginUpdate() => _updateDepth++;

    /// <summary>Ends a batch started by <see cref="BeginUpdate"/> and raises one merged notification.</summary>
    public void EndUpdate()
    {
        if (_updateDepth == 0)
            throw new InvalidOperationException("EndUpdate was called without a matching BeginUpdate.");

        if (--_updateDepth == 0 && _pendingChanges != MarkovChainChangeKind.None)
        {
            var changes = _pendingChanges;
            _pendingChanges = MarkovChainChangeKind.None;
            Changed?.Invoke(this, new MarkovChainChangedEventArgs(changes));
        }
    }

    private void OnChanged(MarkovChainChangeKind kind)
    {
        if (_updateDepth > 0)
        {
            _pendingChanges |= kind;
            return;
        }
        Changed?.Invoke(this, new MarkovChainChangedEventArgs(kind));
    }

    // ------------------------------------------------------------------ helpers

    private string GenerateUniqueStateName()
    {
        for (int n = StateCount + 1; ; n++)
        {
            string candidate = $"S{n}";
            if (IndexOf(candidate) < 0) return candidate;
        }
    }

    private void CheckStateIndex(int index)
    {
        if ((uint)index >= (uint)StateCount)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"State index must be between 0 and {StateCount - 1}.");
    }
}
