namespace MarkovStudio.Data;

/// <summary>
/// Square matrix P of transition probabilities, where P[i, j] = P(X(t+1) = j | X(t) = i).
/// </summary>
/// <remarks>
/// <para>
/// Row-vector convention: each row is the current state, each column the next state, so a
/// distribution evolves as π(t+1) = π(t) × P and every row of a valid matrix sums to 1.
/// </para>
/// <para>
/// This class is pure storage: it can hold "invalid" values (negative numbers, rows that do not
/// sum to 1) because the user may be in the middle of editing. Validity is judged by the
/// validator, never enforced here by silently modifying values.
/// </para>
/// </remarks>
public sealed class TransitionMatrix
{
    private double[,] _values;

    /// <summary>Creates a <paramref name="size"/> × <paramref name="size"/> matrix filled with zeros.</summary>
    public TransitionMatrix(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        _values = new double[size, size];
    }

    /// <summary>Creates a matrix by copying a square two-dimensional array.</summary>
    /// <exception cref="ArgumentException">The array is not square.</exception>
    public static TransitionMatrix FromArray(double[,] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        int rows = values.GetLength(0);
        if (rows != values.GetLength(1))
            throw new ArgumentException(
                $"A transition matrix must be square, but a {rows}×{values.GetLength(1)} array was given.",
                nameof(values));

        var matrix = new TransitionMatrix(rows);
        Array.Copy(values, matrix._values, values.Length);
        return matrix;
    }

    /// <summary>
    /// Wraps an existing square array <b>without copying</b>. Only for internal numerical code that
    /// has just created the array and hands over ownership (avoids a redundant O(n²) copy).
    /// </summary>
    internal static TransitionMatrix Wrap(double[,] values)
    {
        var matrix = new TransitionMatrix(0) { _values = values };
        return matrix;
    }

    /// <summary>Direct access to the storage for internal numerical code (read-only by convention).</summary>
    internal double[,] RawValues => _values;

    /// <summary>Creates the identity matrix (every state transitions to itself with probability 1).</summary>
    public static TransitionMatrix Identity(int size)
    {
        var matrix = new TransitionMatrix(size);
        for (int i = 0; i < size; i++)
            matrix._values[i, i] = 1.0;
        return matrix;
    }

    /// <summary>Number of states (rows = columns).</summary>
    public int Size => _values.GetLength(0);

    /// <summary>Gets or sets P[<paramref name="from"/>, <paramref name="to"/>].</summary>
    public double this[int from, int to]
    {
        get
        {
            CheckIndex(from, nameof(from));
            CheckIndex(to, nameof(to));
            return _values[from, to];
        }
        set
        {
            CheckIndex(from, nameof(from));
            CheckIndex(to, nameof(to));
            _values[from, to] = value;
        }
    }

    /// <summary>Returns a copy of row <paramref name="from"/> (the outgoing distribution of that state).</summary>
    public double[] GetRow(int from)
    {
        CheckIndex(from, nameof(from));
        var row = new double[Size];
        for (int j = 0; j < row.Length; j++)
            row[j] = _values[from, j];
        return row;
    }

    /// <summary>Returns a copy of column <paramref name="to"/> (all probabilities of entering that state).</summary>
    public double[] GetColumn(int to)
    {
        CheckIndex(to, nameof(to));
        var column = new double[Size];
        for (int i = 0; i < column.Length; i++)
            column[i] = _values[i, to];
        return column;
    }

    /// <summary>Sum of row <paramref name="from"/>, computed with compensated summation.</summary>
    public double RowSum(int from) => NumericSum.Compensated(GetRow(from));

    /// <summary>
    /// Inserts a new state at <paramref name="index"/>, adding one row and one column of zeros.
    /// Existing entries keep their values and shift right/down as needed.
    /// </summary>
    public void InsertState(int index)
    {
        if (index < 0 || index > Size)
            throw new ArgumentOutOfRangeException(nameof(index), index, $"Index must be between 0 and {Size}.");

        int newSize = Size + 1;
        var resized = new double[newSize, newSize];
        for (int i = 0; i < Size; i++)
        {
            int targetRow = i < index ? i : i + 1;
            for (int j = 0; j < Size; j++)
            {
                int targetColumn = j < index ? j : j + 1;
                resized[targetRow, targetColumn] = _values[i, j];
            }
        }
        _values = resized;
    }

    /// <summary>Removes the row and column of the state at <paramref name="index"/>.</summary>
    /// <remarks>
    /// Probabilities that pointed to the removed state are discarded, so affected rows will no
    /// longer sum to 1. This is intentional: the validator reports it, and the user decides how
    /// to redistribute the probability mass.
    /// </remarks>
    public void RemoveState(int index)
    {
        CheckIndex(index, nameof(index));

        int newSize = Size - 1;
        var resized = new double[newSize, newSize];
        for (int i = 0, targetRow = 0; i < Size; i++)
        {
            if (i == index) continue;
            for (int j = 0, targetColumn = 0; j < Size; j++)
            {
                if (j == index) continue;
                resized[targetRow, targetColumn++] = _values[i, j];
            }
            targetRow++;
        }
        _values = resized;
    }

    /// <summary>Discards all entries and resizes the matrix to <paramref name="size"/> × <paramref name="size"/> zeros.</summary>
    public void Reset(int size)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        _values = new double[size, size];
    }

    /// <summary>Returns a deep copy of the matrix.</summary>
    public TransitionMatrix Clone() => FromArray(_values);

    /// <summary>Returns a copy of the underlying values as a two-dimensional array.</summary>
    public double[,] ToArray() => (double[,])_values.Clone();

    private void CheckIndex(int index, string paramName)
    {
        if ((uint)index >= (uint)Size)
            throw new ArgumentOutOfRangeException(paramName, index, $"State index must be between 0 and {Size - 1}.");
    }
}
