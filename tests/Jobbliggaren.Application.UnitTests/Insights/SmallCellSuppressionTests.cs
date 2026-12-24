using Jobbliggaren.Application.Insights.Common;
using Jobbliggaren.Application.Insights.Publication;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Insights;

/// <summary>
/// ADR 0212 — which counts may be published. The random tables are judged by an enumeration of every table a reader cannot
/// rule out, which shares no code with the function under test.
/// </summary>
public class SmallCellSuppressionTests
{
    [Fact]
    public void Decide_CountsWithNothingSmallAmongThem_AreAllExact() =>
        Decide(new[,] { { 10, 25 }, { 300, 47 } }).ShouldAllBe(s => s == CellState.Exact);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(9)]
    public void Decide_ACountUnderTen_IsNeverExact(int small)
    {
        var table = new[,] { { small, 40 }, { 50, 60 } };

        Decide(table)[Cell(table, 0, 0)].ShouldBe(CellState.BelowThreshold);
    }

    [Fact]
    public void Decide_AZero_IsShownAsSmallButHidesNothingElse()
    {
        var table = new[,] { { 0, 40 }, { 50, 60 } };

        var states = Decide(table);

        states[Cell(table, 0, 0)].ShouldBe(CellState.BelowThreshold);
        states.Count(s => s == CellState.Withheld).ShouldBe(0);
    }

    [Fact]
    public void Decide_ALoneSmallCell_TakesTheRectangleThatHidesTheFewestAds()
    {
        // 7 is its row's total minus 40, 90 and also its column's total minus the rest, so both sums must lose a number.
        var table = new[,] { { 7, 40, 90 }, { 30, 25, 80 }, { 200, 300, 400 } };

        var states = Decide(table);

        Withheld(states).ShouldBe(
            [Cell(table, 0, 1), Cell(table, 1, 0), Cell(table, 1, 1)], ignoreOrder: true);
    }

    [Fact]
    public void Decide_TwoSmallCellsThatAddUpToEighteen_AreNotLeftAsTwoNines()
    {
        // Two cells labelled "under ten" and an exact sum of 18 say 9 and 9, though each sum hides two of its parts.
        var table = new[,] { { 9, 9 }, { 9, 9 } };

        var states = Decide(table);

        ConsistentValues(table, states)[(0, 0)].Count.ShouldBeGreaterThan(1);
        Withheld(states).ShouldNotBeEmpty();
    }

    [Fact]
    public void Decide_HiddenCellsThatTogetherHoldFewerThanTen_DoNotGetAnExactSum()
    {
        // 4 and 5 hide each other completely, since either can be anything from 0 to 9. But 109 minus 100 is a published 9.
        var table = new[,] { { 4, 5, 100 }, { 50, 60, 70 } };

        var states = Decide(table);

        (states[Cell(table, 0, 2)] == CellState.Exact && states[RowTotal(table, 0)] == CellState.Exact).ShouldBeFalse();
    }

    [Fact]
    public void Decide_ANeighbourThatCannotBeZero_StillLeavesTheCellFreeToBeNine()
    {
        // security-auditor 2026-12-24: without the search up to nine, the 3 under 24 is known to be 0 to 8.
        var table = new[,] { { 24, 9, 6 }, { 3, 3, 4 } };

        ConsistentValues(table, Decide(table))[(1, 0)].Order().ShouldBe(Enumerable.Range(0, 10));
    }

    [Fact]
    public void Decide_AHiddenCellThatAloneJoinsTwoHiddenBlocks_CannotBeSubtractedOut()
    {
        // Every row and every column hides at least two cells, so checking one sum at a time accepts this table as it is.
        // Yet the hidden parts of rows 0 and 1 minus those of columns 0 and 1 leave exactly the cell (1, 2).
        const int big = 100;
        var table = new[,]
        {
            { 6, 7, big, big },
            { 7, 6, 5, big },
            { big, big, 6, 8 },
            { big, big, 7, 6 },
        };

        var states = Decide(table);

        int[] subtraction =
        [
            RowTotal(table, 0), RowTotal(table, 1), ColumnTotal(table, 0), ColumnTotal(table, 1),
            Cell(table, 0, 2), Cell(table, 0, 3), Cell(table, 1, 3),
            Cell(table, 2, 0), Cell(table, 2, 1), Cell(table, 3, 0), Cell(table, 3, 1),
        ];
        subtraction.Any(cell => states[cell] != CellState.Exact).ShouldBeTrue();
    }

    [Fact]
    public void Decide_TheSameCells_GiveTheSameAnswer()
    {
        var table = RandomTable(new Random(7), rows: 6, columns: 9);

        Decide(table).ShouldBe(Decide(table));
    }

    [Fact]
    public void Decide_RandomTables_TellAReaderNoMoreThanTheLabelsDo()
    {
        var random = new Random(20261224);
        var sensitive = 0;
        for (var i = 0; i < 150; i++)
        {
            var table = RandomTable(random, rows: 2, columns: 3);
            var states = Decide(table);

            // With every number of at least ten withheld, only the labels are left to read.
            IReadOnlyList<CellState> labelsOnly =
                [.. states.Select(s => s == CellState.Exact ? CellState.Withheld : s)];
            var published = ConsistentValues(table, states);
            var labels = ConsistentValues(table, labelsOnly);

            for (var cell = 0; cell < states.Count; cell++)
                (states[cell] == CellState.BelowThreshold).ShouldBe(Circulation(table).Cells[cell].Count < 10);

            foreach (var (position, values) in published)
            {
                if (table[position.Row, position.Column] is < 1 or > 9)
                    continue;

                sensitive++;
                values.Count.ShouldBeGreaterThan(1, Describe(table, states));
                values.Order().ShouldBe(labels[position].Order(), Describe(table, states));
            }
        }

        sensitive.ShouldBeGreaterThan(200, "the random tables must hold small cells for this test to say anything");
    }

    [Fact]
    public void Decide_ABalanceThatDoesNotAddUp_IsRefused() =>
        Should.Throw<ArgumentException>(() => SmallCellSuppression.Decide(2, [new CountedCell(12, 0, 1)]));

    [Fact]
    public void Decide_ANegativeCount_IsRefused() =>
        Should.Throw<ArgumentException>(() => SmallCellSuppression.Decide(1, [new CountedCell(-1, 0, 0)]));

    // Rows are balances 1.., columns follow, and the grand total closes the chain through balance 0.
    private static (int Balances, List<CountedCell> Cells) Circulation(int[,] table)
    {
        var (rows, columns) = (table.GetLength(0), table.GetLength(1));
        var cells = new List<CountedCell>();
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < columns; c++)
                cells.Add(new CountedCell(table[r, c], 2 + r, 2 + rows + c));
        }

        for (var r = 0; r < rows; r++)
            cells.Add(new CountedCell(Enumerable.Range(0, columns).Sum(c => table[r, c]), 0, 2 + r));

        for (var c = 0; c < columns; c++)
            cells.Add(new CountedCell(Enumerable.Range(0, rows).Sum(r => table[r, c]), 2 + rows + c, 1));

        cells.Add(new CountedCell(table.Cast<int>().Sum(), 1, 0));
        return (2 + rows + columns, cells);
    }

    private static int Cell(int[,] table, int row, int column) => row * table.GetLength(1) + column;

    private static int RowTotal(int[,] table, int row) => table.Length + row;

    private static int ColumnTotal(int[,] table, int column) => table.Length + table.GetLength(0) + column;

    private static IReadOnlyList<CellState> Decide(int[,] table)
    {
        var (balances, cells) = Circulation(table);
        return SmallCellSuppression.Decide(balances, cells);
    }

    private static int[] Withheld(IReadOnlyList<CellState> states) =>
        [.. Enumerable.Range(0, states.Count).Where(i => states[i] == CellState.Withheld)];

    private static int[,] RandomTable(Random random, int rows, int columns)
    {
        var table = new int[rows, columns];
        for (var r = 0; r < rows; r++)
        {
            for (var c = 0; c < columns; c++)
                table[r, c] = random.Next(10) < 6 ? random.Next(10) : random.Next(10, 26);
        }

        return table;
    }

    /// <summary>
    /// Every value each cell of a two-row table can hold in some table that fits the publication. A small cell moves by at
    /// most nine, and then no other cell needs to move further, so a withheld count is tried nine up and nine down. For each
    /// column the sums the other columns can reach are listed first, which tries every table without writing each one out.
    /// </summary>
    private static Dictionary<(int Row, int Column), HashSet<int>> ConsistentValues(int[,] table, IReadOnlyList<CellState> states)
    {
        var (_, truth) = Circulation(table);
        var columns = table.GetLength(1);
        var pairs = Enumerable.Range(0, columns).Select(Pairs).ToArray();
        var values = new Dictionary<(int, int), HashSet<int>>();
        for (var c = 0; c < columns; c++)
        {
            values[(0, c)] = [];
            values[(1, c)] = [];
            var others = Enumerable.Range(0, columns).Where(o => o != c)
                .Aggregate(new HashSet<(int, int)> { (0, 0) }, (sums, o) => Add(sums, pairs[o]));
            foreach (var (first, second) in pairs[c])
            {
                if (!others.Any(sum => FitsRows(sum.Item1 + first, sum.Item2 + second)))
                    continue;

                values[(0, c)].Add(first);
                values[(1, c)].Add(second);
            }
        }

        return values;

        List<(int First, int Second)> Pairs(int c) =>
            [.. from first in Candidates(Cell(table, 0, c))
                from second in Candidates(Cell(table, 1, c))
                where Fits(ColumnTotal(table, c), first + second)
                select (first, second)];

        static HashSet<(int, int)> Add(HashSet<(int, int)> sums, List<(int First, int Second)> column) =>
            [.. from sum in sums from pair in column select (sum.Item1 + pair.First, sum.Item2 + pair.Second)];

        bool FitsRows(int first, int second) =>
            Fits(RowTotal(table, 0), first) && Fits(RowTotal(table, 1), second) && Fits(truth.Count - 1, first + second);

        IEnumerable<int> Candidates(int cell) => states[cell] switch
        {
            CellState.Exact => [truth[cell].Count],
            CellState.BelowThreshold => truth[cell].Count == 0 ? [0] : Enumerable.Range(0, 10),
            _ => Enumerable.Range(truth[cell].Count - 9, 19).Where(v => v >= 10),
        };

        bool Fits(int cell, int value) => states[cell] switch
        {
            CellState.Exact => value == truth[cell].Count,
            CellState.BelowThreshold => value < 10,
            _ => value >= 10,
        };
    }

    private static string Describe(int[,] table, IReadOnlyList<CellState> states) =>
        $"[{string.Join(", ", table.Cast<int>())}] published as [{string.Join(", ", states)}]";
}
