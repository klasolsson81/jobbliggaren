using Jobbliggaren.Application.Resumes.Abstractions;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// Where one dated entry ends and the next begins in a run of lines that carries no blank line
/// (#2249), which runs are prose rather than an entry (#2347), and the same anchor reading over blocks
/// of a whole document for the heading detector (#2345). A boundary is cut only where the
/// document admits exactly one reading of it. Two kinds of evidence can make a reading unique
/// (#2353): the vocabularies (an organisation form, a known place) and the extractor's line geometry
/// (a joined wrap, an indent). A boundary that is still ambiguous or unreadable is not cut, and the
/// run stays one entry.
/// </summary>
internal static class EntryBoundaries
{
    private const int MaxHeaderLength = 120;

    private enum Layout
    {
        // "2020 – 2023" / "Role — Employer"
        PeriodFirst,

        // "Role — Employer 2020 – 2023"
        DatedHeader,

        // "Role — Employer" / "2020 – 2023"
        OneLineHeader,

        // "Role" / "Employer" / "2020 – 2023"
        TwoLineHeader,
    }

    private readonly record struct Anchor(Layout Layout, int Start, int DateLine);

    /// <summary>The entries of a split run, and the lines above its first entry.</summary>
    internal sealed record RunSplit(IReadOnlyList<CvLine> Lead, IReadOnlyList<IReadOnlyList<CvLine>> Entries);

    /// <summary>
    /// The run's entries and the lines above the first, or null when the run has no readable first
    /// anchor: none, one that admits more than one reading, or a dated line above it. With one anchor
    /// the run is one entry below its lead (#2347); a cut between two entries needs two anchors. A
    /// line containing <paramref name="excludedName"/> is never a header.
    /// </summary>
    internal static RunSplit? Split(IReadOnlyList<CvLine> lines, string? excludedName, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(lines);

        if (ReadableFirstAnchor(lines, excludedName, vocabulary) is not { } first)
            return null;

        var anchors = new List<Anchor> { first };
        var previousDateLine = first.DateLine;
        for (var i = first.DateLine + 1; i < lines.Count; i++)
        {
            if (StartAt(lines, i, first.Layout, previousDateLine, excludedName, vocabulary) is not { } anchor)
                continue;

            anchors.Add(anchor);
            previousDateLine = i;
        }

        var entries = new List<IReadOnlyList<CvLine>>(anchors.Count);
        for (var a = 0; a < anchors.Count; a++)
        {
            var start = anchors[a].Start;
            var end = a + 1 < anchors.Count ? anchors[a + 1].Start : lines.Count;
            entries.Add([.. lines.Skip(start).Take(end - start)]);
        }

        return new RunSplit([.. lines.Take(first.Start)], entries);
    }

    /// <summary>The number of lines above the run's first readable anchor, or null when it has none:
    /// the reading <see cref="Split"/> starts from.</summary>
    internal static int? FirstEntryStart(IReadOnlyList<CvLine> lines, string? excludedName, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(lines);
        return ReadableFirstAnchor(lines, excludedName, vocabulary)?.Start;
    }

    /// <summary>
    /// A line written as prose rather than as part of an entry's header (#2347): a list item, a line
    /// longer than a header can be, or a line ending in a sentence or clause mark. A single word ending
    /// in '.', '!' or '?' is a title with a stray mark and no prose; a single word ending in ':', ';'
    /// or ',' introduces or continues something and is prose.
    /// </summary>
    internal static bool IsProseLine(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var trimmed = line.Trim();
        if (trimmed.Length == 0)
            return false;

        if (IsProseByForm(trimmed))
            return true;

        return CvLineShapes.EndsInClauseMark(trimmed)
            && !(CvLineShapes.EndsInSentenceMark(trimmed) && CvLineShapes.IsSingleWord(trimmed));
    }

    /// <summary>A line written as prose whatever mark ends it (#2347): a list item, or a line longer than a
    /// header can be.</summary>
    internal static bool IsProseByForm(string line)
    {
        ArgumentNullException.ThrowIfNull(line);

        var trimmed = line.Trim();
        return IsBulletLine(trimmed) || trimmed.Length > MaxHeaderLength;
    }

    /// <summary>A run with no entry evidence: no line is dated, and every line is prose (#2347) or in a
    /// label's scope (#2345).</summary>
    internal static bool IsProseRun(IReadOnlyList<CvLine> run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return run.All(line => !IsDated(line.Text) && (line.InLabelScope || IsProseLine(line.Text)));
    }

    // The first anchor, refused when a dated line stands above it: a range there is a dated entry the
    // rule could not read (#2249 D3's fallback).
    private static Anchor? ReadableFirstAnchor(IReadOnlyList<CvLine> lines, string? excludedName, EntryVocabulary vocabulary)
    {
        if (FirstAnchor(lines, excludedName, vocabulary) is not { } first)
            return null;

        for (var i = 0; i < first.Start; i++)
        {
            if (IsDated(lines[i].Text))
                return null;
        }

        return first;
    }

    // A bulleted line is content, never a header.
    private static bool IsBulletLine(string line) => CvLineShapes.IsMarkerLed(line);

    private static Anchor? FirstAnchor(IReadOnlyList<CvLine> lines, string? excludedName, EntryVocabulary vocabulary)
    {
        var f = 0;
        while (f < lines.Count && !IsRangeRow(lines[f].Text) && !EndsInRange(lines[f].Text))
            f++;

        if (f == lines.Count)
            return null;

        if (!IsRangeRow(lines[f].Text))
        {
            return IsDatedHeader(lines[f], excludedName, vocabulary) && HasOneReading(lines, f, -1, excludedName, vocabulary)
                ? new Anchor(Layout.DatedHeader, f, f)
                : null;
        }

        if (f == 0)
        {
            return lines.Count > 1 && IsCompleteHeader(lines[1], excludedName, vocabulary)
                ? new Anchor(Layout.PeriodFirst, 0, 0)
                : null;
        }

        if (EmployerAnchor(lines, f, -1, excludedName, vocabulary) is { } employer)
            return employer;

        if (IsCompleteHeader(lines[f - 1], excludedName, vocabulary))
        {
            if (HasOneReading(lines, f - 1, -1, excludedName, vocabulary))
                return new Anchor(Layout.OneLineHeader, f - 1, f);

            // "Montör" / "Exempel AB · Heltid" or "Butik Nord · Exempel AB": a dotted line below a line
            // that can be its role is the lower line of a two-line header (#2574).
            if (!vocabulary.Dotted.IsHeader(lines[f - 1].Text))
                return null;
        }

        return f == 2
            && CouldHeadTheRange(lines[0], lines[1], excludedName)
            && IsHeaderShaped(lines[1], excludedName)
            && !SplitsIntoFields(lines[1].Text)
                ? new Anchor(Layout.TwoLineHeader, 0, 2)
                : null;
    }

    // Where the entry whose date sits on line i starts, read in the run's layout — or null. In a run
    // whose header sits above its date, an employer line above the date is read first, whatever the
    // run's layout (#2353 rule B). In a period-first run the line above a date ends the entry before.
    // In a run that opened with a one-line header, "Montör · Exempel AB" is one too, whatever stands
    // above it (#2574). The run's first header has no such run to go by, so there the line above decides.
    private static Anchor? StartAt(
        IReadOnlyList<CvLine> lines, int i, Layout layout, int previousDateLine, string? excludedName,
        EntryVocabulary vocabulary)
    {
        if (layout != Layout.PeriodFirst
            && IsRangeRow(lines[i].Text)
            && EmployerAnchor(lines, i, previousDateLine, excludedName, vocabulary) is { } employer)
        {
            return employer;
        }

        return layout switch
        {
            Layout.DatedHeader when IsDatedHeader(lines[i], excludedName, vocabulary)
                && (HasOneReading(lines, i, previousDateLine, excludedName, vocabulary)
                    || vocabulary.Dotted.IsRoleThenEmployer(lines[i].Text))
                => new Anchor(layout, i, i),
            Layout.PeriodFirst when IsRangeRow(lines[i].Text)
                && i - previousDateLine >= 2
                && i + 1 < lines.Count
                && IsCompleteHeader(lines[i + 1], excludedName, vocabulary)
                && (i - 1 == previousDateLine + 1 || !CouldHeadTheRange(lines[i - 1], lines[i], excludedName))
                => new Anchor(layout, i, i),
            Layout.OneLineHeader when IsRangeRow(lines[i].Text)
                && i - 1 > previousDateLine
                && IsCompleteHeader(lines[i - 1], excludedName, vocabulary)
                && (HasOneReading(lines, i - 1, previousDateLine, excludedName, vocabulary)
                    || vocabulary.Dotted.IsRoleThenEmployer(lines[i - 1].Text))
                => new Anchor(layout, i - 1, i),
            // #2353 rule C: in a two-line run, "X, known place" is an organisation line too.
            Layout.TwoLineHeader when IsRangeRow(lines[i].Text)
                && i - 2 > previousDateLine
                && IsHeaderShaped(lines[i - 1], excludedName)
                && (!SplitsIntoFields(lines[i - 1].Text) || vocabulary.IsCommaPlaceLine(lines[i - 1].Text))
                && CouldHeadTheRange(lines[i - 2], lines[i - 1], excludedName)
                => new Anchor(layout, i - 2, i),
            _ => null,
        };
    }

    // #2353 (senior-cto-advisor D8, rule B and point 4 (ii)): an employer line ("Exempel AB, Göteborg")
    // directly above the range on line dateLine. A line above it that can head the range is its role,
    // and the two are a two-line header; otherwise the employer line heads the entry alone.
    private static Anchor? EmployerAnchor(
        IReadOnlyList<CvLine> lines, int dateLine, int previousDateLine, string? excludedName,
        EntryVocabulary vocabulary)
    {
        var employer = dateLine - 1;
        if (employer <= previousDateLine
            || !IsHeaderShaped(lines[employer], excludedName)
            || !vocabulary.IsEmployerLine(lines[employer].Text))
        {
            return null;
        }

        return employer - 1 > previousDateLine
            && CouldHeadTheRange(lines[employer - 1], lines[employer], excludedName)
                ? new Anchor(Layout.TwoLineHeader, employer - 1, dateLine)
                : new Anchor(Layout.OneLineHeader, employer, dateLine);
    }

    // A one-line header admits one reading only when the line above it cannot be the upper line of
    // a two-line header. Otherwise intro + "Role — Employer" and "Role" / "Employer, City" read alike.
    // A header whose second field names an organisation and whose first does not is a role and its
    // employer, so the line above is not part of it (#2353 rule A).
    private static bool HasOneReading(
        IReadOnlyList<CvLine> lines, int headerLine, int previousDateLine, string? excludedName,
        EntryVocabulary vocabulary) =>
        headerLine - 1 <= previousDateLine
        || vocabulary.IsRoleOrgLine(lines[headerLine].Text)
        || !CouldHeadTheRange(lines[headerLine - 1], lines[headerLine], excludedName);

    // #2353 rule D: a line cannot head the range below it when the extractor joined it from a wrap,
    // when it opens with a list glyph (IsHeaderShaped), or when it starts further right than the line
    // below it by more than one space, which is a list item's indent.
    private static bool CouldHeadTheRange(CvLine line, CvLine below, string? excludedName) =>
        IsHeaderShaped(line, excludedName)
        && !IsDated(line.Text)
        && !line.Provenance.Joined
        && !IsIndentedUnder(line, below);

    private static bool IsIndentedUnder(CvLine line, CvLine below) =>
        line.Provenance.Left is { } left
        && below.Provenance.Left is { } belowLeft
        && (below.Provenance.SpaceWidth ?? line.Provenance.SpaceWidth) is { } space
        && left - belowLeft > space;

    private static bool IsRangeRow(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0
            && !IsBulletLine(trimmed)
            && DatePatterns.TryStripTrailingDateRange(trimmed, out var head)
            && head.Length == 0;
    }

    private static bool EndsInRange(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0 && DatePatterns.TryStripTrailingDateRange(trimmed, out _);
    }

    private static bool IsDated(string line)
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0 && (DatePatterns.IsDateOnlyLine(trimmed) || EndsInRange(trimmed));
    }

    /// <summary>"Role — Employer 2020 – 2023": a complete header that ends in its own date range. Without a
    /// vocabulary no middle dot is read as a separator (#2574).</summary>
    internal static bool IsDatedHeader(CvLine line, string? excludedName, EntryVocabulary? vocabulary = null)
    {
        var trimmed = line.Text.Trim();
        return DatePatterns.TryStripTrailingDateRange(trimmed, out var head)
            && head.Length > 0
            && IsHeaderShaped(ShapeText(line, head), excludedName)
            && IsCompleteHeader(line, excludedName, vocabulary);
    }

    // #2351 (senior-cto-advisor D5): a line the extractor joined from a layout wrap has the shape of
    // its first physical segment, which is what these predicates read before the join. Its fields
    // are read on the whole line, so the organisation is the whole second field.
    private static string ShapeText(CvLine line, string text) =>
        line.Provenance.FirstSegmentLength is { } length && length < text.Length ? text[..length] : text;

    private static bool IsHeaderShaped(CvLine line, string? excludedName) =>
        IsHeaderShaped(ShapeText(line, line.Text.Trim()), excludedName);

    private static bool IsHeaderShaped(string line, string? excludedName)
    {
        var trimmed = line.Trim();
        return trimmed.Length > 0
            && trimmed.Length <= MaxHeaderLength
            && !IsBulletLine(trimmed)
            && !DatePatterns.IsDateOnlyLine(trimmed)
            && !CvLineShapes.EndsInClauseMark(trimmed)
            && !trimmed.Contains(':', StringComparison.Ordinal)
            && (excludedName is null || !trimmed.Contains(excludedName, StringComparison.OrdinalIgnoreCase));
    }

    // Every caller asks for a line beside a period, which is what a dotted header needs (#2574).
    private static bool IsCompleteHeader(CvLine line, string? excludedName, EntryVocabulary? vocabulary)
    {
        var trimmed = line.Text.Trim();
        if (!IsHeaderShaped(line, excludedName))
            return false;

        return vocabulary?.Dotted.IsHeader(trimmed) == true
            || (CvLineShapes.TryReadHeaderFields(trimmed, out _, out _, out var separator)
                && (!char.IsLower(trimmed[0]) || CvLineShapes.ReadsLowercaseHeader(separator)));
    }

    private static bool SplitsIntoFields(string line) =>
        CvLineShapes.TryReadHeaderFields(line, out _, out _, out _);

    /// <summary>
    /// A block of a document's lines, [<paramref name="Start"/>, <paramref name="End"/>), read with
    /// <paramref name="Head"/> in place of line <paramref name="Start"/> when it is set: the text after
    /// an inline heading's colon (#2345).
    /// </summary>
    internal readonly record struct AnchorBlock(int Start, int End, string? Head);

    /// <summary>
    /// <see cref="EntryBoundaries.FirstEntryStart"/> and <see cref="Split"/>'s anchor walk, read over
    /// blocks of one document (#2345, ADR 0195). The first anchor's reading depends on the block's start
    /// only through the three lines above the first line that ends in a date range, and the walk's
    /// reading of a date line depends on the previous date line only while that line is within three
    /// lines of it. A query therefore reads a window of at most five lines, and the walk past that reach
    /// reads a per-layout table. The cost is linear in the document's characters as well as in its lines.
    /// </summary>
    internal sealed class DocumentAnchors
    {
        // StartAt reads a date line the same way for every previous date line this far above it or more.
        private const int WalkReach = 4;

        // FirstAnchor reads the three lines above its first line that ends in a date range and the one
        // below it; StartAt reads the two lines above its date line and the one below it.
        private const int WindowAbove = 3;
        private const int WindowBelow = 2;
        private const int StartAtAbove = 2;

        private readonly CvLine[] _lines;
        private readonly EntryVocabulary _vocabulary;

        // The first line at or after i that ends in a date range, and the count of dated lines above i.
        private readonly int[] _nextRanged;
        private readonly int[] _datedAbove;

        // Per layout, built on first use: the first line at or after i that StartAt reads as an anchor
        // with no previous date line within its reach.
        private readonly int[]?[] _nextStart = new int[]?[Enum.GetValues<Layout>().Length];

        // The readings of windows that hold no head, each made once.
        private readonly Dictionary<(int From, int To), Anchor?> _firstAnchors = [];
        private readonly Dictionary<(Layout Layout, int Previous, int End), int?> _nearWalks = [];

        // How often each line's text has been handed to FirstAnchor or StartAt.
        private readonly int[] _handOffs;

        /// <summary>The anchor reading over the organisation forms and no place, the heading detector's
        /// vocabulary, so every caller of the detector reads the same entries.</summary>
        internal DocumentAnchors(IReadOnlyList<string> lines, CvParsingLexiconData lexicon)
        {
            ArgumentNullException.ThrowIfNull(lines);
            ArgumentNullException.ThrowIfNull(lexicon);

            _vocabulary = EntryVocabulary.WithoutPlaces(lexicon);
            _lines = new CvLine[lines.Count];
            _handOffs = new int[lines.Count];
            _nextRanged = new int[lines.Count + 1];
            _datedAbove = new int[lines.Count + 1];
            for (var i = 0; i < lines.Count; i++)
            {
                _lines[i] = new CvLine(lines[i], CvLineProvenance.Unmeasured);
                _datedAbove[i + 1] = _datedAbove[i] + (IsDated(lines[i]) ? 1 : 0);
            }

            _nextRanged[lines.Count] = lines.Count;
            for (var i = lines.Count - 1; i >= 0; i--)
                _nextRanged[i] = EndsInRange(lines[i]) ? i : _nextRanged[i + 1];
        }

        /// <summary>How often line <paramref name="line"/>'s text, or the head that stands for it, has been
        /// handed to the anchor reading: the count that pins the linear bound.</summary>
        internal int HandOffs(int line) => _handOffs[line];

        /// <summary>A dated line stands in [<paramref name="from"/>, <paramref name="to"/>) (#2365).</summary>
        internal bool HoldsDatedLine(int from, int to) => _datedAbove[to] > _datedAbove[from];

        /// <summary>The document line where the block's first readable anchor starts, or null: what
        /// <see cref="EntryBoundaries.FirstEntryStart"/> answers on the block's lines.</summary>
        internal int? FirstEntryStart(AnchorBlock block) => ReadableFirst(block)?.Start;

        /// <summary>The number of anchors <see cref="Split"/> reads in the block, counted up to
        /// <paramref name="limit"/>.</summary>
        internal int AnchorCountUpTo(AnchorBlock block, int limit)
        {
            if (limit <= 0 || ReadableFirst(block) is not { } first)
                return 0;

            var count = 1;
            var previous = first.DateLine;
            while (count < limit && NextDateLine(block, first.Layout, previous) is { } next)
            {
                count++;
                previous = next;
            }

            return count;
        }

        private Anchor? ReadableFirst(AnchorBlock block)
        {
            // Start and End only: a block's head is CV text and never goes into a message.
            if (block.Start < 0 || block.Start > block.End || block.End > _lines.Length)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(block), $"The block [{block.Start}, {block.End}) lies outside a document of {_lines.Length} lines.");
            }

            if (block.Start == block.End)
                return null;

            var f = block.Head is not { } head ? _nextRanged[block.Start]
                : EndsInRange(head) ? block.Start
                : _nextRanged[block.Start + 1];
            if (f >= block.End)
                return null;

            var from = Math.Max(block.Start, f - WindowAbove);
            if (FirstAnchorIn(block, from, Math.Min(block.End, f + WindowBelow)) is not { } anchor)
                return null;

            var start = from + anchor.Start;
            return HasDatedLineAbove(block, start)
                ? null
                : anchor with { Start = start, DateLine = from + anchor.DateLine };
        }

        // FirstAnchor on the window [from, to), read once per window unless the block's head stands in it.
        private Anchor? FirstAnchorIn(AnchorBlock block, int from, int to)
        {
            if (HoldsHead(block, from, to))
                return FirstAnchor(Window(block, from, to), excludedName: null, _vocabulary);

            if (!_firstAnchors.TryGetValue((from, to), out var anchor))
            {
                anchor = FirstAnchor(Window(block, from, to), excludedName: null, _vocabulary);
                _firstAnchors[(from, to)] = anchor;
            }

            return anchor;
        }

        // ReadableFirstAnchor's refusal: a dated line between the block's start and its first anchor.
        private bool HasDatedLineAbove(AnchorBlock block, int start)
        {
            if (start == block.Start)
                return false;

            if (block.Head is not { } head)
                return _datedAbove[start] > _datedAbove[block.Start];

            return IsDated(head) || _datedAbove[start] > _datedAbove[block.Start + 1];
        }

        // The walk's next date line after `previous`, as Split reads it on the block's lines.
        private int? NextDateLine(AnchorBlock block, Layout layout, int previous)
        {
            if (NearDateLine(block, layout, previous) is { } near)
                return near;

            if (previous + WalkReach >= block.End)
                return null;

            var next = (_nextStart[(int)layout] ??= BuildNextStart(layout))[previous + WalkReach];

            // A period-first anchor reads the line below its date, which a block's last line does not have.
            var end = layout == Layout.PeriodFirst ? block.End - 1 : block.End;
            return next < end ? next : null;
        }

        // The walk within its reach of `previous`. Its windows hold the lines previous - 2 to
        // previous + 4. While the block starts above them, they depend on the block only through where
        // it ends among them, so the reading is made once per layout, previous date line and end.
        private int? NearDateLine(AnchorBlock block, Layout layout, int previous)
        {
            if (block.Start + WindowAbove - 1 >= previous)
                return WalkNear(block, layout, previous);

            var key = (layout, previous, Math.Min(block.End, previous + WalkReach + WindowBelow - 1));
            if (!_nearWalks.TryGetValue(key, out var near))
            {
                near = WalkNear(block, layout, previous);
                _nearWalks[key] = near;
            }

            return near;
        }

        private int? WalkNear(AnchorBlock block, Layout layout, int previous)
        {
            var near = Math.Min(block.End, previous + WalkReach);
            for (var i = previous + 1; i < near; i++)
            {
                var from = Math.Max(block.Start, i - WindowAbove);
                var window = Window(block, from, Math.Min(block.End, i + WindowBelow));
                if (StartAt(window, i - from, layout, previous - from, excludedName: null, _vocabulary) is not null)
                    return i;
            }

            return null;
        }

        private int[] BuildNextStart(Layout layout)
        {
            var next = new int[_lines.Length + 1];
            next[_lines.Length] = _lines.Length;
            for (var i = _lines.Length - 1; i >= 0; i--)
            {
                var from = i - StartAtAbove;
                var reads = i >= WalkReach
                    && StartAt(Window(block: null, from, Math.Min(_lines.Length, i + WindowBelow)), i - from, layout,
                        i - WalkReach - from, excludedName: null, _vocabulary) is not null;
                next[i] = reads ? i : next[i + 1];
            }

            return next;
        }

        // The one place a line's text is handed to FirstAnchor or StartAt, counted per line.
        private CvLine[] Window(AnchorBlock? block, int from, int to)
        {
            var window = new CvLine[to - from];
            Array.Copy(_lines, from, window, 0, to - from);
            for (var i = from; i < to; i++)
                _handOffs[i]++;

            if (block is { Head: { } head } holder && HoldsHead(holder, from, to))
                window[holder.Start - from] = new CvLine(head, CvLineProvenance.Unmeasured);

            return window;
        }

        private static bool HoldsHead(AnchorBlock block, int from, int to) =>
            block.Head is not null && block.Start >= from && block.Start < to;
    }
}

/// <summary>
/// The vocabularies an entry header is read against (#2353, senior-cto-advisor D8): the lexicon's
/// organisation forms and the place lexicon.
/// </summary>
internal readonly struct EntryVocabulary(CvParsingLexiconData lexicon, CvPlaceLexicon places)
{
    /// <summary>The organisation forms and no place: the heading detector's vocabulary (#2345, ADR 0195),
    /// so every caller of the detector reads the same entries.</summary>
    internal static EntryVocabulary WithoutPlaces(CvParsingLexiconData lexicon) => new(lexicon, CvPlaceLexicon.Empty);

    /// <summary>The headers that write the employer before the role, for the field reader (#2420).</summary>
    internal EmployerFirstHeader EmployerFirst => new(lexicon, places);

    /// <summary>The headers that glue the role and the employer with a middle dot (#2574).</summary>
    internal DottedHeader Dotted => new(lexicon, places);

    internal bool IsOrganisation(string line) => lexicon.IsOrganisation(line);

    /// <summary>The field names a university or a högskola, and nothing else (#2420).</summary>
    internal bool IsSchool(string field) => lexicon.IsSchool(field);

    /// <summary>"Exempel AB, Göteborg": the first field names an organisation and the second a place.</summary>
    internal bool IsEmployerLine(string line) =>
        CvLineShapes.TryReadHeaderFields(line, out var first, out var second, out _)
        && lexicon.IsOrganisation(first)
        && ContactPatterns.IsBarePlace(second, CvLineShapes.CaseOf(line), places);

    /// <summary>"Testare — Exempel AB": the second field names an organisation and the first does not.</summary>
    internal bool IsRoleOrgLine(string line) =>
        CvLineShapes.TryReadHeaderFields(line, out var first, out var second, out _)
        && lexicon.IsOrganisation(second)
        && !lexicon.IsOrganisation(first);

    /// <summary>"Exempel Konsult, Göteborg": a comma and a known place after it.</summary>
    internal bool IsCommaPlaceLine(string line) =>
        CvLineShapes.TryReadHeaderFields(line, out _, out var second, out var separator)
        && CvLineShapes.IsCommaSeparator(separator)
        && ContactPatterns.IsBarePlace(second, CvLineShapes.CaseOf(line), places);

    /// <summary>A line the vocabularies read as an organisation: one that names an organisation
    /// ("Exempel AB", "Exempel AB, Göteborg"), or "X, known place".</summary>
    internal bool IsOrganisationLine(string line) => IsOrganisation(line) || IsCommaPlaceLine(line);
}
