using System.Buffers;
using System.Text;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Turns a PDF's layout wraps back into the author's lines (#2353, senior-cto-advisor D4, column edge
/// per its 2026-11-27 point 1). A line end is a layout wrap when the next line's first word, plus the
/// line's own smallest space, would not have fitted before the column's edge, which is the document's
/// furthest line end. Nothing is tuned. An author's line can end there too, so a wrap becomes one space
/// only when the two lines are on one page and overlap horizontally, the next line opens no list item,
/// and one of these says that the line goes on:
/// <list type="bullet">
/// <item>the next line opens with a lower-case letter and the line has no terminator at its end;</item>
/// <item>(#2349) the line belongs to a list item, its marker written or drawn, and the next line starts
/// at that item's text indent, within the item's own space width;</item>
/// <item>(#2349) the PDF tags the two ends as one marked-content element, and the document never breaks
/// a line inside an element (<see cref="BreaksLinesInsideAnElement"/>);</item>
/// <item>(#2349) the line's own text is unfinished: it ends in a comma, in an open parenthesis or in a
/// word of <see cref="PdfUnfinishedLineEndings"/>.</item>
/// </list>
/// The last three never join a row of fields: a line that ends in a date or holds a gap as wide as a
/// tab. Such a line runs to the edge whatever it says.
/// Every other line end is the author's. The text keeps every character: only a joined seam's
/// <c>'\n'</c> becomes <c>' '</c>.
/// </summary>
internal static class PdfLineJoiner
{
    private static readonly SearchValues<char> Terminators = SearchValues.Create(".!?:;…");

    internal sealed record Joined(string Text, CvTextProvenance Provenance);

    // Word writes the letter o as the marker of a second-level list (measured 2026-12-25). It is also a
    // Swedish word (short for "och"), so only the gap after it tells the two apart, and it is not in
    // CvLineShapes' marker set, which is read without geometry.
    private const char LetterMarker = 'o';

    /// <summary>
    /// A list item's text indent, its first line's space width (#2349), and whether its marker also
    /// stands beside headers: a drawn dot leads a timeline's, and a number leads a numbered one.
    /// </summary>
    internal readonly record struct ListItem(double TextIndent, double SpaceWidth, bool MayBeHeader = false);

    /// <summary>
    /// <paramref name="text"/> is the extracted text; <paramref name="lines"/> are its physical lines in
    /// the same order. Null when the two do not index each other.
    /// </summary>
    internal static Joined? Join(string text, IReadOnlyList<PdfPageLines.PhysicalLine> lines)
    {
        var textLines = text.Split('\n');
        if (lines.Count == 0 || textLines.Length != lines.Count)
            return null;

        var edge = lines.Max(l => l.Right);
        var elementsAreWhole = !BreaksLinesInsideAnElement(lines);
        var builder = new StringBuilder(text.Length);
        var provenance = new List<CvLineProvenance>();
        var first = 0;
        var item = ItemOf(lines[0], textLines[0]);
        builder.Append(textLines[0]);
        for (var i = 1; i < lines.Count; i++)
        {
            var overItsPeriod = i - first == 1 && i + 1 < lines.Count
                && IsPeriodUnder(lines[i - 1], lines[i], lines[i + 1], textLines[i + 1]);
            if (IsWrap(
                lines[i - 1], textLines[i - 1], lines[i], textLines[i], edge, item, elementsAreWhole, overItsPeriod))
            {
                builder.Append(' ').Append(textLines[i]);
                continue;
            }

            provenance.Add(Provenance(lines[first], textLines[first], joined: i - first > 1));
            builder.Append('\n').Append(textLines[i]);
            first = i;
            item = ItemOf(lines[i], textLines[i]);
        }

        provenance.Add(Provenance(lines[first], textLines[first], joined: lines.Count - first > 1));
        var result = builder.ToString();
        return new Joined(result, CvTextProvenance.For(result, provenance));
    }

    /// <param name="elementsAreWhole">
    /// The document shows no line broken inside a marked-content element, so sharing one is evidence.
    /// </param>
    /// <param name="overItsPeriod">
    /// The two lines stand alone over a period at their own left edge: an employer over its role (#2420) has
    /// that shape, so neither a drawn dot nor a shared element says they are one line.
    /// </param>
    internal static bool IsWrap(
        PdfPageLines.PhysicalLine previous, string previousText,
        PdfPageLines.PhysicalLine next, string nextText,
        double edge, ListItem? item = null, bool elementsAreWhole = false, bool overItsPeriod = false)
    {
        if (previous.Page != next.Page || previous.SpaceWidth is not { } space)
            return false;

        var didNotFit = previous.Right + space + next.FirstWordWidth > edge;
        if (!didNotFit || !previous.OverlapsInX(next))
            return false;

        // A line at the marker's indent is a new item.
        var atTextIndent = item is { } listItem
            && Math.Abs(next.Left - listItem.TextIndent) <= listItem.SpaceWidth;

        // Before any refusal: the personnummer scan never reads across a line end, so a number the layout
        // split inside a list item would go unflagged.
        if (atTextIndent && item is { MayBeHeader: false } && SplitsAPersonnummer(previousText, nextText))
            return true;

        if (OpensItem(next, nextText, space))
            return false;

        var opening = nextText.TrimStart();
        var ending = previousText.TrimEnd();
        if (opening.Length == 0 || ending.Length == 0)
            return false;

        if (char.IsLower(opening[0]) && !Terminators.Contains(ending[^1]))
            return true;

        if (IsRowOfFields(previous, previousText))
            return false;

        // A forced wrap inside a list item whose next line sits at the item's text indent continues the
        // item, whatever it opens with.
        if (atTextIndent && item is { MayBeHeader: false })
            return true;

        // A heading and the text under it differ in size, and an entry's date line is never a tail.
        if (previous.Band is not { } band || next.Band?.Size != band.Size || IsDated(opening))
            return false;

        // A timeline draws the same dot beside a header, so where the PDF tags the two lines apart they
        // are apart.
        if (!overItsPeriod
            && ((atTextIndent
                    && (previous.LastElement is null || next.FirstElement is null || ShareAnElement(previous, next)))
                || (elementsAreWhole && ShareAnElement(previous, next))))
        {
            return true;
        }

        return (atTextIndent || Math.Abs(next.Left - previous.Left) <= space) && IsUnfinished(ending);
    }

    private static bool IsPeriodUnder(
        PdfPageLines.PhysicalLine first, PdfPageLines.PhysicalLine second,
        PdfPageLines.PhysicalLine below, string belowText) =>
        below.Page == second.Page
        && first.SpaceWidth is { } space
        && Math.Abs(second.Left - first.Left) <= space
        && Math.Abs(below.Left - first.Left) <= space
        && !string.IsNullOrWhiteSpace(belowText)
        && DatePatterns.IsDateOnlyLine(belowText.Trim());

    // A line that opens with a list marker, and has a word after it, starts an item. Its text begins at
    // that word, or at the line's own start when the marker is drawn beside it.
    internal static ListItem? ItemOf(PdfPageLines.PhysicalLine line, string text)
    {
        if (line.Words.Count < 2 || line.SpaceWidth is not { } space)
            return null;

        if (HasWrittenMarker(line, text))
        {
            return new ListItem(
                line.Words[1].Left, line.SpaceWidthFrom(1) ?? space,
                MayBeHeader: CvLineShapes.TryLeadEnumerator(text, out _));
        }

        return line.HasDrawnMarker ? new ListItem(line.Left, space, MayBeHeader: true) : null;
    }

    /// <summary>
    /// The document shows an authored line end inside a marked-content element (#2349): the next line's
    /// first word would have fitted before the element's own widest line end. Word keeps a manual line
    /// break inside its paragraph's element, and Chrome a line end under <c>white-space: pre-line</c>
    /// (measured 2026-12-25), so in such a document two lines of one element are not one line.
    /// </summary>
    internal static bool BreaksLinesInsideAnElement(IReadOnlyList<PdfPageLines.PhysicalLine> lines)
    {
        for (var start = 0; start < lines.Count;)
        {
            var end = start + 1;
            var edge = lines[start].Right;
            while (end < lines.Count && ShareAnElement(lines[end - 1], lines[end]))
                edge = Math.Max(edge, lines[end++].Right);

            for (var i = start + 1; i < end; i++)
            {
                // A line of one word has no space of its own; its point size is more than one.
                var space = lines[i - 1].SpaceWidth ?? lines[i].SpaceWidth ?? lines[i].Band?.Size ?? 0;
                if (lines[i - 1].Right + space + lines[i].FirstWordWidth <= edge)
                    return true;
            }

            start = end;
        }

        return false;
    }

    private static bool ShareAnElement(PdfPageLines.PhysicalLine previous, PdfPageLines.PhysicalLine next) =>
        previous.LastElement is { } element && element == next.FirstElement
        && previous.Page == next.Page && previous.OverlapsInX(next);

    private static bool OpensItem(PdfPageLines.PhysicalLine line, string text, double spaceAbove) =>
        line.HasDrawnMarker || CvLineShapes.TryLeadMarker(text, out _) || OpensLetterItem(line, text, spaceAbove);

    // The two lines read as one hold a personnummer that neither holds alone. The scanner's own date and
    // checksum test decides, on the text the import scans, so such a line end has one reading.
    private static bool SplitsAPersonnummer(string previous, string next) =>
        PersonnummerIn($"{previous} {next}") > PersonnummerIn(previous) + PersonnummerIn(next);

    private static int PersonnummerIn(string text) => PersonnummerScanner.Scan(
        PersonnummerTextNormalizer.Normalize(text, PersonnummerGapProfile.ExtractedDocumentText)).Count;

    // A list number is a marker of its own line only: on the next line it can be a wrapped number.
    private static bool HasWrittenMarker(PdfPageLines.PhysicalLine line, string text) =>
        CvLineShapes.TryLeadMarker(text, out _)
        || CvLineShapes.TryLeadEnumerator(text, out _)
        || OpensLetterItem(line, text, spaceAbove: null);

    // The letter o is a marker when the gap after it is wider than two word spaces. A line of two words
    // has no other gap to measure, so it takes the space of the line above.
    private static bool OpensLetterItem(PdfPageLines.PhysicalLine line, string text, double? spaceAbove)
    {
        var trimmed = text.TrimStart();
        return line.Words.Count >= 2
            && trimmed.Length >= 2 && trimmed[0] == LetterMarker && char.IsWhiteSpace(trimmed[1])
            && (line.SpaceWidthFrom(1) ?? spaceAbove) is { } space
            && line.Words[1].Left - line.Words[0].Right > 2 * space;
    }

    // A line that ends in a date, or whose words stand further apart than its point size after its
    // marker, is fields set beside each other: a role, and a period or a town at the right margin.
    private static bool IsRowOfFields(PdfPageLines.PhysicalLine line, string text)
    {
        var from = HasWrittenMarker(line, text) ? 1 : 0;
        return (line.Band is { } band && line.WidestGapFrom(from) > band.Size && !IsSpreadEvenly(line, from))
            || DatePatterns.StripTrailingDate(text).Length < text.Length;
    }

    // Justified text shares the room a long next word leaves among all the line's gaps, so they are alike
    // however wide they are. Two gaps can be two tabs.
    private static bool IsSpreadEvenly(PdfPageLines.PhysicalLine line, int from) =>
        line.Words.Count - from > 3
        && line.SpaceWidthFrom(from) is { } narrowest && line.WidestGapFrom(from) <= 2 * narrowest;

    private static bool IsDated(string text) =>
        DatePatterns.IsDateOnlyLine(text)
        || DatePatterns.TryStripTrailingDateRange(text, out _)
        || DatePatterns.DateRange().Match(text) is { Success: true, Index: 0 };

    private static bool IsUnfinished(string ending) =>
        ending[^1] == ','
        || ending.Count(c => c == '(') > ending.Count(c => c == ')')
        || PdfUnfinishedLineEndings.Contains(ending[(ending.LastIndexOfAny([' ', '\t', '\u00A0']) + 1)..]);

    // What the segmenter reads of a line is its first physical segment.
    private static CvLineProvenance Provenance(PdfPageLines.PhysicalLine first, string firstText, bool joined) =>
        new(joined ? firstText.Trim().Length : null, first.Left, first.SpaceWidth);
}
