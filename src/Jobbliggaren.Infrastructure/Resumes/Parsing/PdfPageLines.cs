using UglyToad.PdfPig.Content;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The physical lines of one PDF page, as PdfPig's <c>ContentOrderTextExtractor.GetText</c> (0.1.16)
/// lays them out, with the geometry <c>GetText</c> discards (#2353, senior-cto-advisor D4).
/// <c>GetText</c> stays the text source. This type groups the same letters by <c>GetText</c>'s own
/// line-break test and aligns each output line's non-whitespace characters to its letters. A page
/// whose lines or characters do not align yields null.
/// </summary>
internal static class PdfPageLines
{
    /// <summary>
    /// What <c>GetText</c> reads of one letter, and the letter's index on the page (#2349; -1 when the
    /// caller has no page).
    /// </summary>
    internal readonly record struct GlyphBox(
        string Value, double StartX, double EndX, double BaselineY, double PointSize, int Index = -1);

    /// <summary>The bounding box of a shape the page paints, in the letters' coordinates (#2349).</summary>
    internal readonly record struct ShapeBox(double Left, double Bottom, double Right, double Top);

    internal readonly record struct Word(double Left, double Right);

    /// <summary>
    /// The baselines of one line's non-whitespace letters, highest and lowest, and the largest of
    /// their rounded point sizes (#2365). A line set on one baseline has <c>Top == Bottom</c>.
    /// </summary>
    internal readonly record struct BaselineBand(double Top, double Bottom, int Size);

    /// <summary>One output line of <c>GetText</c>: its page and where its words sit, in PDF points.</summary>
    internal sealed record PhysicalLine(int Page, IReadOnlyList<Word> Words)
    {
        /// <summary>Set by <see cref="Align"/>; null on a line built without its letters.</summary>
        public BaselineBand? Band { get; init; }

        /// <summary>The page indexes of the line's first and last non-whitespace letter.</summary>
        public int FirstLetter { get; init; } = -1;

        public int LastLetter { get; init; } = -1;

        /// <summary>
        /// A list marker is drawn beside the line instead of written in it (#2349, see
        /// <see cref="WithDrawnMarkers"/>).
        /// </summary>
        public bool HasDrawnMarker { get; init; }

        /// <summary>
        /// The marked-content element of the page that holds the line's first letter, and the one that
        /// holds its last (#2349); null when the PDF tags no such letter.
        /// </summary>
        public int? FirstElement { get; init; }

        public int? LastElement { get; init; }

        public double Left => Words[0].Left;

        public double Right => Words[^1].Right;

        /// <summary>The two lines' horizontal extents intersect.</summary>
        public bool OverlapsInX(PhysicalLine other) => Left < other.Right && other.Left < Right;

        public double FirstWordWidth => Words[0].Right - Words[0].Left;

        /// <summary>The line's smallest gap between two words; null for a one-word line.</summary>
        public double? SpaceWidth { get; } = SmallestGap(Words, 0);

        /// <summary>
        /// The smallest gap between two words from word <paramref name="from"/> on; null when there is
        /// none or it is not positive.
        /// </summary>
        public double? SpaceWidthFrom(int from) => SmallestGap(Words, from);

        /// <summary>The widest gap between two words from word <paramref name="from"/> on; 0 for none.</summary>
        public double WidestGapFrom(int from)
        {
            var widest = 0.0;
            for (var i = from + 1; i < Words.Count; i++)
                widest = Math.Max(widest, Words[i].Left - Words[i - 1].Right);

            return widest;
        }

        private static double? SmallestGap(IReadOnlyList<Word> words, int from)
        {
            double? smallest = null;
            for (var i = from + 1; i < words.Count; i++)
            {
                var gap = words[i].Left - words[i - 1].Right;
                if (smallest is null || gap < smallest)
                    smallest = gap;
            }

            return smallest > 0 ? smallest : null;
        }
    }

    internal static IReadOnlyList<PhysicalLine>? Read(Page page, string pageText)
    {
        var lines = Align(page.Number, pageText, [.. page.Letters.Select((l, i) => new GlyphBox(
            l.Value, l.StartBaseLine.X, l.EndBaseLine.X, l.StartBaseLine.Y, l.PointSize, i))]);
        if (lines is null)
            return null;

        // #2349: what the page says beside its letters. Neither reading may cost the measurement: a
        // page not measured leaves the whole document unjoined.
        lines = OrUnchanged(lines, l => WithElements(l, page.Letters, page.GetMarkedContents()));
        return OrUnchanged(lines, l => PdfReadingOrder.IsUpright(page) ? WithDrawnMarkers(l, ShapesOf(page)) : l);
    }

    /// <summary>
    /// <paramref name="read"/> over the lines, or the lines as they were when it fails (#2349).
    /// </summary>
    internal static IReadOnlyList<PhysicalLine> OrUnchanged(
        IReadOnlyList<PhysicalLine> lines,
        Func<IReadOnlyList<PhysicalLine>, IReadOnlyList<PhysicalLine>> read)
    {
        try
        {
            return read(lines);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return lines;
        }
    }

    // Pairs of a shape and a line one page may cost. A CV page has under a hundred lines and a few
    // hundred small shapes; a page past the bound is read as one without drawn markers.
    private const int MaxMarkerPairs = 1_000_000;

    private static IEnumerable<ShapeBox> ShapesOf(Page page)
    {
        foreach (var path in page.Paths)
        {
            if (!path.IsClipping && (path.IsFilled || path.IsStroked) && path.GetBoundingRectangle() is { } box)
                yield return new ShapeBox(box.Left, box.Bottom, box.Right, box.Top);
        }
    }

    /// <summary>
    /// The lines with <see cref="PhysicalLine.HasDrawnMarker"/> set where a shape stands beside them as
    /// a list marker does (#2349). With S the line's own point size, such a shape:
    /// <list type="bullet">
    /// <item>is at most S wide and S high, and neither side is more than twice the other, so a rule, an
    /// underline and an accent bar are not markers;</item>
    /// <item>has its middle between the line's baseline and half of S above it, so a dot centred beside a
    /// wrapped item is no marker of the item's second line;</item>
    /// <item>ends left of the line's first letter, by less than 2 S.</item>
    /// </list>
    /// Measured from Chrome 159 at 8 to 12 pt (2026-12-25): a disc, circle or square is 0.27-0.33 S and a
    /// CSS timeline dot 0.55 S, its middle 0.23-0.34 S above the baseline and its gap 0.55-1.07 S. The gap
    /// is 7.5-8.25 pt at every size, so it grows in S as the text gets smaller.
    /// </summary>
    internal static IReadOnlyList<PhysicalLine> WithDrawnMarkers(
        IReadOnlyList<PhysicalLine> lines, IEnumerable<ShapeBox> shapes)
    {
        var largest = lines.Max(l => l.Band?.Size ?? 0);
        var most = MaxMarkerPairs / lines.Count;
        var candidates = shapes.Where(s => IsMarkerShaped(s, largest)).Take(most + 1).ToList();
        if (candidates.Count == 0 || candidates.Count > most)
            return lines;

        return [.. lines.Select(line => candidates.Exists(s => StandsBeside(s, line))
            ? line with { HasDrawnMarker = true }
            : line)];
    }

    // A box that is not finite fails every comparison.
    private static bool IsMarkerShaped(ShapeBox shape, double size)
    {
        var width = shape.Right - shape.Left;
        var height = shape.Top - shape.Bottom;
        return width > 0 && height > 0 && width <= size && height <= size
            && width <= 2 * height && height <= 2 * width;
    }

    private static bool StandsBeside(ShapeBox shape, PhysicalLine line)
    {
        if (line.Band is not { } band || !IsMarkerShaped(shape, band.Size))
            return false;

        var middle = (shape.Bottom + shape.Top) / 2;
        var gap = line.Left - shape.Right;
        return middle >= band.Bottom && middle <= band.Top + band.Size / 2.0 && gap >= 0 && gap < 2 * band.Size;
    }

    /// <summary>
    /// The lines with the marked-content element of their first and last letter (#2349). An element
    /// counts when it has a marked-content identifier, which is what ties it to the document's
    /// structure; a letter in several takes the innermost. The walk keeps its own stack, because the
    /// nesting is the file's.
    /// </summary>
    internal static IReadOnlyList<PhysicalLine> WithElements(
        IReadOnlyList<PhysicalLine> lines, IReadOnlyList<Letter> letters, IReadOnlyList<MarkedContentElement> roots)
    {
        if (roots.Count == 0)
            return lines;

        // Only the letters that end a line are looked up, so the map stays the size of the page's lines.
        var elements = new Dictionary<Letter, int?>(ReferenceEqualityComparer.Instance);
        foreach (var line in lines)
        {
            elements[letters[line.FirstLetter]] = null;
            elements[letters[line.LastLetter]] = null;
        }

        var next = 0;
        var pending = new Stack<(MarkedContentElement Element, int? Parent)>();
        for (var i = roots.Count - 1; i >= 0; i--)
            pending.Push((roots[i], null));

        while (pending.TryPop(out var top))
        {
            var (element, id) = top;
            if (element.IsArtifact)
                continue;

            if (element.MarkedContentIdentifier >= 0)
                id = next++;

            if (id is not null)
            {
                foreach (var letter in element.Letters)
                {
                    if (elements.ContainsKey(letter))
                        elements[letter] = id;
                }
            }

            foreach (var child in element.Children)
                pending.Push((child, id));
        }

        return [.. lines.Select(line => line with
        {
            FirstElement = elements[letters[line.FirstLetter]],
            LastElement = elements[letters[line.LastLetter]],
        })];
    }

    /// <summary>
    /// The page's lines with their words, or null when the letters do not group into exactly the
    /// lines of <paramref name="pageText"/> or a line's characters differ from its letters'.
    /// </summary>
    internal static IReadOnlyList<PhysicalLine>? Align(int page, string pageText, IReadOnlyList<GlyphBox> letters)
    {
        var textLines = SplitLines(pageText);
        var groups = Group(letters);
        if (groups.Count != textLines.Length)
            return null;

        var lines = new List<PhysicalLine>(textLines.Length);
        for (var k = 0; k < textLines.Length; k++)
        {
            if (Words(textLines[k], groups[k]) is not { Count: > 0 } words)
                return null;

            lines.Add(new PhysicalLine(page, words)
            {
                Band = BandOf(groups[k]),
                FirstLetter = groups[k].Find(l => CarriesText(l.Value)).Index,
                LastLetter = groups[k].FindLast(l => CarriesText(l.Value)).Index,
            });
        }

        return lines;
    }

    /// <summary>The page text's lines, as <see cref="Align"/> indexes them.</summary>
    internal static string[] SplitLines(string pageText) =>
        pageText.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');

    // The letters Words aligns: a whitespace letter carries no baseline of the line's own.
    private static BaselineBand BandOf(List<GlyphBox> group)
    {
        var top = double.NegativeInfinity;
        var bottom = double.PositiveInfinity;
        var size = 0;
        foreach (var letter in group)
        {
            if (!CarriesText(letter.Value))
                continue;

            top = Math.Max(top, letter.BaselineY);
            bottom = Math.Min(bottom, letter.BaselineY);
            size = Math.Max(size, RoundedSize(letter.PointSize));
        }

        return new BaselineBand(top, bottom, size);
    }

    // GetText starts a new line at a letter whose value is not " " when IsNewline holds against the
    // previous non-whitespace letter. A space letter never starts a line.
    private static List<List<GlyphBox>> Group(IReadOnlyList<GlyphBox> letters)
    {
        var groups = new List<List<GlyphBox>> { new() };
        GlyphBox? nonWhitespacePrevious = null;
        var seenAny = false;
        foreach (var letter in letters)
        {
            if (string.IsNullOrEmpty(letter.Value))
                continue;

            if (letter.Value != " " && seenAny && nonWhitespacePrevious is { } previous && IsNewline(previous, letter))
                groups.Add([]);

            groups[^1].Add(letter);
            seenAny = true;
            if (CarriesText(letter.Value))
                nonWhitespacePrevious = letter;
        }

        return groups;
    }

    /// <summary>A letter's value that is neither empty nor whitespace.</summary>
    internal static bool CarriesText(string value) => !string.IsNullOrWhiteSpace(value);

    // PdfPig 0.1.16 ContentOrderTextExtractor.IsNewline, on the same inputs.
    private static bool IsNewline(GlyphBox previous, GlyphBox letter) =>
        AreApart(
            Math.Abs(previous.BaselineY - letter.BaselineY),
            RoundedSize(previous.PointSize),
            RoundedSize(letter.PointSize));

    /// <summary>A point size as <c>GetText</c>'s line-break test rounds it.</summary>
    internal static int RoundedSize(double pointSize) => (int)Math.Round(pointSize);

    /// <summary>
    /// <c>GetText</c>'s line-break test: two baselines <paramref name="gap"/> points apart are on
    /// different lines when the gap exceeds 0.9 times the smaller rounded point size.
    /// </summary>
    internal static bool AreApart(double gap, int size, int otherSize) => gap > Math.Min(size, otherSize) * 0.9;

    // Each non-whitespace character of the line is taken by the next letter's characters, in order; a
    // word is a run of them between whitespace in the line. Null when the two sequences differ.
    private static List<Word>? Words(string line, List<GlyphBox> group)
    {
        var stream = new List<(char C, GlyphBox Letter)>();
        foreach (var letter in group)
        {
            foreach (var c in letter.Value)
            {
                if (!char.IsWhiteSpace(c))
                    stream.Add((c, letter));
            }
        }

        var words = new List<Word>();
        var position = 0;
        GlyphBox? first = null;
        GlyphBox? last = null;
        foreach (var c in line)
        {
            if (char.IsWhiteSpace(c))
            {
                if (first is { } start && last is { } end)
                    words.Add(new Word(start.StartX, end.EndX));
                first = null;
                continue;
            }

            if (position >= stream.Count || stream[position].C != c)
                return null;

            first ??= stream[position].Letter;
            last = stream[position].Letter;
            position++;
        }

        if (first is { } lastStart && last is { } lastEnd)
            words.Add(new Word(lastStart.StartX, lastEnd.EndX));

        return position == stream.Count ? words : null;
    }
}
