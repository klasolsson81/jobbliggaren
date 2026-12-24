using Jobbliggaren.Application.Insights.Common;

namespace Jobbliggaren.Application.Insights.Publication;

/// <summary>
/// One counted cell. It is counted out of one balance and into another, and every balance adds up: what goes in equals
/// what goes out. <c>P(l) = Σ G(l,g)</c> is a balance that the group cells enter and the total leaves.
/// </summary>
/// <param name="Decided">The state an earlier decision gave the cell. It is kept as it is.</param>
/// <param name="HasLabel">
/// Whether the publication says why a hidden number is missing. An occupation group is left out without a word, so its
/// count can be anything to a reader.
/// </param>
public readonly record struct CountedCell(
    int Count, int From, int To, CellState? Decided = null, bool HasLabel = true);

/// <summary>
/// Decides which counts may be published (ADR 0212). A count under <see cref="Threshold"/> never is. A larger one is
/// withheld when it would help a reader work out a smaller one.
/// </summary>
/// <remarks>
/// <para>
/// <b>The promise.</b> For every cell that holds 1 to 9 ads, the published numbers tell a reader nothing beyond what the
/// labels already say: neither a narrower range for the cell, nor that a group of hidden cells holds fewer than ten
/// ads together. The reader is one who sees everything that is published and knows which counts are zero, which is not
/// sensitive. A table for which the promise cannot be kept is refused with <see cref="SmallCountExposedException"/>.
/// </para>
/// <para>
/// <b>Why it is exact and not a rule of thumb.</b> Because each cell sits between two balances, the tables consistent
/// with a publication are the circulations of a network, and a cell can take another value exactly when a cycle of hidden
/// cells can carry the change. Checking one sum at a time misses two cases: a hidden cell that alone joins two groups of
/// hidden cells is the difference of their sums, and two cells labelled "under ten" that add up to 18 are both 9.
/// </para>
/// <para>
/// <b>What is withheld.</b> The cycle that hides the fewest ads. Withholding only widens what a reader must consider, so
/// a cell already protected stays protected, and one pass over the cells is enough.
/// </para>
/// <para>
/// <b>Cells without a label.</b> The search first treats them as labelled, which also protects against a reader who has
/// guessed which missing counts are small and which are large. Only where that leads nowhere does it use that they can be
/// anything, zero included. So the stronger reader is protected in nearly every table, and the promised one in all.
/// </para>
/// </remarks>
public static class SmallCellSuppression
{
    /// <summary>The smallest number that may be published (security-auditor 2026-10-18, #2090).</summary>
    public const int Threshold = 10;

    /// <param name="balanceCount">The number of balances; a cell names them 0 to <paramref name="balanceCount"/> - 1.</param>
    /// <param name="cells">Every cell of the publication, also those no surface shows.</param>
    /// <returns>The state of each cell, in the order given.</returns>
    /// <exception cref="ArgumentException">A count is negative or a balance does not add up.</exception>
    /// <exception cref="SmallCountExposedException">The decided cells leave no way to protect a small count.</exception>
    public static IReadOnlyList<CellState> Decide(int balanceCount, IReadOnlyList<CountedCell> cells)
    {
        ArgumentNullException.ThrowIfNull(cells);
        RequireBalance(balanceCount, cells);

        var search = new Search(balanceCount, cells);
        for (var cell = 0; cell < cells.Count; cell++)
        {
            var count = cells[cell].Count;
            if (count is 0 or >= Threshold)
                continue;

            // Down to zero, up to ten and up to nine. In the second search the hidden small cells may hold ten as well, so it
            // asks whether the numbers alone reveal that the cell, with others or without, stays under ten. The third is
            // needed too: where a label alone stops a neighbour from being zero, the first two can leave a cell at 0 to 8.
            search.Protect(cell, raise: false, units: count, cap: Threshold - 1);
            search.Protect(cell, raise: true, units: Threshold - count, cap: Threshold);
            search.Protect(cell, raise: true, units: Threshold - 1 - count, cap: Threshold - 1);
        }

        return search.States;
    }

    private static void RequireBalance(int balanceCount, IReadOnlyList<CountedCell> cells)
    {
        var balance = new long[balanceCount];
        foreach (var cell in cells)
        {
            if (cell.Count < 0)
                throw new ArgumentException("A count is negative.", nameof(cells));

            balance[cell.From] -= cell.Count;
            balance[cell.To] += cell.Count;
        }

        if (Array.Exists(balance, b => b != 0))
            throw new ArgumentException("A balance does not add up, so the cells do not describe one table.", nameof(cells));
    }

    private sealed class Search
    {
        private readonly int[] _counts;
        private readonly int[] _from;
        private readonly int[] _to;
        private readonly int[][] _cellsAt;
        private readonly CellState[] _states;
        private readonly bool[] _isFixed;
        private readonly bool[] _hasLabel;

        // The table the reader cannot rule out, as far as the current cell has been moved in it.
        private readonly int[] _values;

        // Whether a hidden cell without a label can be anything in that table.
        private bool _missingCanBeAnything;

        private readonly int[] _arrivedBy;
        private readonly bool[] _reached;
        private readonly long[] _cost;
        private readonly Stack<int> _open = new();
        private readonly PriorityQueue<int, (long Cost, int Balance)> _queue = new();

        public Search(int balanceCount, IReadOnlyList<CountedCell> cells)
        {
            _counts = [.. cells.Select(c => c.Count)];
            _from = [.. cells.Select(c => c.From)];
            _to = [.. cells.Select(c => c.To)];
            _states = [.. cells.Select(c => c.Decided ?? (c.Count >= Threshold ? CellState.Exact : CellState.BelowThreshold))];
            _isFixed = [.. cells.Select(c => c.Decided == CellState.Exact)];
            _hasLabel = [.. cells.Select(c => c.HasLabel)];
            _values = new int[cells.Count];
            _arrivedBy = new int[balanceCount];
            _reached = new bool[balanceCount];
            _cost = new long[balanceCount];

            var cellsAt = new List<int>[balanceCount];
            for (var balance = 0; balance < balanceCount; balance++)
                cellsAt[balance] = [];

            for (var cell = 0; cell < cells.Count; cell++)
            {
                // A zero is known, so it can carry no change.
                if (_counts[cell] == 0)
                    continue;

                cellsAt[_from[cell]].Add(cell);
                cellsAt[_to[cell]].Add(cell);
            }

            _cellsAt = [.. cellsAt.Select(c => c.ToArray())];
        }

        public IReadOnlyList<CellState> States => _states;

        /// <summary>
        /// Moves the cell by <paramref name="units"/> in a table the reader cannot rule out, and withholds the numbers
        /// that stand in the way. It stops short only where the labels themselves, and no number, set the limit.
        /// </summary>
        /// <exception cref="SmallCountExposedException">A decided number, which cannot be withheld, sets the limit.</exception>
        public void Protect(int cell, bool raise, int units, int cap)
        {
            Array.Copy(_counts, _values, _counts.Length);

            var (start, end) = raise ? (_to[cell], _from[cell]) : (_from[cell], _to[cell]);
            _missingCanBeAnything = false;
            units -= Move(start, end, cell, units, cap);
            _missingCanBeAnything = true;
            units -= Move(start, end, cell, units, cap);

            // The flow is as large as it can be. If it could be larger without the decided numbers, they are the limit.
            if (units > 0 && FindCheapestPath(start, end, cell, cap, throughDecided: true))
                throw new SmallCountExposedException();
        }

        private int Move(int start, int end, int cell, int units, int cap)
        {
            var moved = 0;
            while (moved < units && (FindHiddenPath(start, end, cell, cap) || FindCheapestPath(start, end, cell, cap)))
                moved += Follow(start, end, units - moved, cap);

            return moved;
        }

        /// <summary>A path of cells that are hidden already. Nearly every search ends here.</summary>
        private bool FindHiddenPath(int start, int end, int except, int cap)
        {
            Array.Clear(_reached);
            _open.Clear();
            _reached[start] = true;
            _open.Push(start);

            while (_open.TryPop(out var balance))
            {
                foreach (var cell in _cellsAt[balance])
                {
                    if (_states[cell] == CellState.Exact || cell == except)
                        continue;

                    var next = OtherEnd(cell, balance);
                    if (_reached[next] || Room(cell, balance, cap) == 0)
                        continue;

                    _reached[next] = true;
                    _arrivedBy[next] = cell;
                    if (next == end)
                        return true;

                    _open.Push(next);
                }
            }

            return false;
        }

        /// <summary>The path that hides the fewest ads. Ties fall to the balance and cell that come first.</summary>
        private bool FindCheapestPath(int start, int end, int except, int cap, bool throughDecided = false)
        {
            Array.Clear(_reached);
            Array.Fill(_cost, long.MaxValue);
            _queue.Clear();
            _cost[start] = 0;
            _queue.Enqueue(start, (0, start));

            while (_queue.TryDequeue(out var balance, out _))
            {
                if (balance == end)
                    return true;

                if (_reached[balance])
                    continue;

                _reached[balance] = true;
                foreach (var cell in _cellsAt[balance])
                {
                    var next = OtherEnd(cell, balance);
                    if (cell == except || (_isFixed[cell] && !throughDecided) || _reached[next] || Room(cell, balance, cap) == 0)
                        continue;

                    var cost = _cost[balance] + (_states[cell] == CellState.Exact ? _counts[cell] : 0);
                    if (cost >= _cost[next])
                        continue;

                    _cost[next] = cost;
                    _arrivedBy[next] = cell;
                    _queue.Enqueue(next, (cost, next));
                }
            }

            return false;
        }

        private int Follow(int start, int end, int units, int cap)
        {
            for (var balance = end; balance != start;)
            {
                var cell = _arrivedBy[balance];
                balance = OtherEnd(cell, balance);
                units = Math.Min(units, Room(cell, balance, cap));
            }

            for (var balance = end; balance != start;)
            {
                var cell = _arrivedBy[balance];
                balance = OtherEnd(cell, balance);
                if (_states[cell] == CellState.Exact)
                    _states[cell] = CellState.Withheld;

                _values[cell] += _from[cell] == balance ? units : -units;
            }

            return units;
        }

        private int OtherEnd(int cell, int balance) => _from[cell] == balance ? _to[cell] : _from[cell];

        /// <summary>How far the cell can move when a change leaves <paramref name="balance"/> through it.</summary>
        private int Room(int cell, int balance, int cap)
        {
            var isSmall = _states[cell] == CellState.BelowThreshold;
            var canBeAnything = _missingCanBeAnything && !_hasLabel[cell];
            if (_from[cell] == balance)
                return (isSmall && !canBeAnything ? cap : int.MaxValue) - _values[cell];

            return _values[cell] - (isSmall || canBeAnything ? 0 : Threshold);
        }
    }
}
