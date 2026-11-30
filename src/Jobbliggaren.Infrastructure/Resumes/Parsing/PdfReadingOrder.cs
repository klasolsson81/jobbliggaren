using System.Text;
using UglyToad.PdfPig.Content;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The order a PDF page's lines are read in (#2365). <c>GetText</c> follows the content stream, and
/// a producer may write a page's lines in another order than the page shows them: a browser's
/// print-to-PDF writes each page's body text before its headings. Where a page admits exactly one
/// reading, its lines are read top to bottom; every other page keeps the stream's order.
/// <para>A page admits one reading when all of these hold:</para>
/// <list type="bullet">
/// <item>its lines were measured by <see cref="PdfPageLines.Read"/> and there are at least two;</item>
/// <item>the page is not rotated and every letter on it stands upright;</item>
/// <item>no two lines share a baseline band by <c>GetText</c>'s own line-break test
/// (<see cref="PdfPageLines.AreApart"/>): two lines on one band are two columns or an overprint;</item>
/// <item>read top to bottom, every line overlaps the next horizontally: two lines that stand apart
/// belong to two columns.</item>
/// </list>
/// Whole lines move. No line is split, joined or changed, and pages keep their order.
/// </summary>
internal static class PdfReadingOrder
{
    /// <summary>
    /// One page as it is read: its text, its measured lines in the same order (null when the page
    /// was not measured), and whether that order differs from the stream's.
    /// </summary>
    internal sealed record PageReading(
        string Text, IReadOnlyList<PdfPageLines.PhysicalLine>? Lines, bool Reordered);

    /// <summary>
    /// The page is not rotated and every non-whitespace letter is horizontal. A page that cannot be
    /// asked is not upright, so it keeps the stream's order.
    /// </summary>
    internal static bool IsUpright(Page page)
    {
        try
        {
            if (page.Rotation.Value != 0)
                return false;

            foreach (var letter in page.Letters)
            {
                if (!string.IsNullOrWhiteSpace(letter.Value) && letter.TextOrientation != TextOrientation.Horizontal)
                    return false;
            }

            return true;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// <paramref name="pageText"/> is one page of <c>GetText</c>; <paramref name="lines"/> are its
    /// measured lines in the same order, or null. The page comes back unchanged unless it admits
    /// one reading that differs from the stream's order.
    /// </summary>
    internal static PageReading Read(
        string pageText, IReadOnlyList<PdfPageLines.PhysicalLine>? lines, bool upright)
    {
        if (lines is null || !upright || TopToBottom(lines) is not { } order)
            return new PageReading(pageText, lines, Reordered: false);

        var textLines = PdfPageLines.SplitLines(pageText);
        if (textLines.Length != lines.Count)
            return new PageReading(pageText, lines, Reordered: false);

        var text = new StringBuilder(pageText.Length);
        var moved = new PdfPageLines.PhysicalLine[order.Length];
        for (var k = 0; k < order.Length; k++)
        {
            if (k > 0)
                text.Append('\n');

            text.Append(textLines[order[k]]);
            moved[k] = lines[order[k]];
        }

        return new PageReading(text.ToString(), moved, Reordered: true);
    }

    /// <summary>
    /// The stream indexes of <paramref name="lines"/> in top-to-bottom order, or null when the lines
    /// are already in that order or do not admit one reading. Sorting costs O(n log n) and both
    /// checks are linear.
    /// </summary>
    internal static int[]? TopToBottom(IReadOnlyList<PdfPageLines.PhysicalLine> lines)
    {
        var count = lines.Count;
        if (count < 2)
            return null;

        var bands = new PdfPageLines.BaselineBand[count];
        var order = new int[count];
        for (var i = 0; i < count; i++)
        {
            if (lines[i].Band is not { } band || !IsFinite(band, lines[i]))
                return null;

            bands[i] = band;
            order[i] = i;
        }

        // Highest baseline first; two lines at one height keep the stream's order.
        Array.Sort(order, (a, b) =>
        {
            var byTop = bands[b].Top.CompareTo(bands[a].Top);
            return byTop != 0 ? byTop : a.CompareTo(b);
        });

        var inStreamOrder = true;
        for (var k = 0; k < count && inStreamOrder; k++)
            inStreamOrder = order[k] == k;

        if (inStreamOrder)
            return null;

        return NoTwoShareABand(order, bands) && NeighboursOverlap(order, lines) ? order : null;
    }

    private static bool IsFinite(PdfPageLines.BaselineBand band, PdfPageLines.PhysicalLine line) =>
        double.IsFinite(band.Top) && double.IsFinite(band.Bottom)
        && double.IsFinite(line.Left) && double.IsFinite(line.Right);

    // Every pair, in linear time. Once each band lies wholly below the one before it, the gap from a
    // line grows with every line further away, and a pair's tolerance is set by its smaller size. So
    // a line shares a band with some line at least its own size exactly when it shares one with the
    // nearest such line above it or below it.
    private static bool NoTwoShareABand(int[] order, PdfPageLines.BaselineBand[] bands)
    {
        for (var k = 1; k < order.Length; k++)
        {
            if (!(bands[order[k - 1]].Bottom > bands[order[k]].Top))
                return false;
        }

        var nearest = new Stack<int>();
        for (var k = 0; k < order.Length; k++)
        {
            var size = bands[order[k]].Size;
            while (nearest.Count > 0 && bands[order[nearest.Peek()]].Size < size)
                nearest.Pop();

            if (nearest.Count > 0 && Share(bands[order[nearest.Peek()]], bands[order[k]]))
                return false;

            nearest.Push(k);
        }

        nearest.Clear();
        for (var k = order.Length - 1; k >= 0; k--)
        {
            var size = bands[order[k]].Size;
            while (nearest.Count > 0 && bands[order[nearest.Peek()]].Size <= size)
                nearest.Pop();

            if (nearest.Count > 0 && Share(bands[order[k]], bands[order[nearest.Peek()]]))
                return false;

            nearest.Push(k);
        }

        return true;
    }

    private static bool Share(PdfPageLines.BaselineBand upper, PdfPageLines.BaselineBand lower) =>
        !PdfPageLines.AreApart(upper.Bottom - lower.Top, upper.Size, lower.Size);

    private static bool NeighboursOverlap(int[] order, IReadOnlyList<PdfPageLines.PhysicalLine> lines)
    {
        for (var k = 1; k < order.Length; k++)
        {
            if (!lines[order[k - 1]].OverlapsInX(lines[order[k]]))
                return false;
        }

        return true;
    }
}
