using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

// The second reading of a section (#2574, ADR 0193 amendment 2026-12-26). The first reading knows no
// middle dot, and an entry it can build is never read again. A block of lines where no entry can be built
// is read once more with the dot written as the dash, and only when every line in it is understood: each
// line with a dot or a date is a header whose two names are known, or that header's date. The reading is
// kept only when it gives exactly those headers, their dates and every word of the block.
internal sealed partial class HeadingDrivenResumeSegmenter
{
    // One occurrence of a typed heading, read: its entries, and the lines set aside beside them.
    private readonly record struct Occurrence(
        IReadOnlyList<OccurrenceEntry> Entries, IReadOnlyList<ParsedSectionEntry> Routed, bool ReadsADot = false);

    // A header of a block: the row its entry begins on, its own row, and what it says.
    private readonly record struct BlockHeader(int Opens, int Row, string Role, string Employer, string Date);

    // The lines between two blank lines, by row, end excluded.
    private readonly record struct Block(int Start, int End, IReadOnlyList<BlockHeader> Headers);

    private static Occurrence ReadWithDots(
        IReadOnlyList<CvLine> body, ParsedSectionKind kind, EntryVocabulary vocabulary,
        Func<IReadOnlyList<CvLine>, Occurrence> read)
    {
        if (!body.Any(line => DottedHeader.HoldsADot(line.Text)))
            return read(body);

        CvLine[] lines = [.. body.Select((line, row) => line with { Row = row })];
        var written = read(lines);
        var blocks = DottedBlocks(lines, written, kind, vocabulary);
        if (blocks.Count == 0)
            return written;

        var reread = read(WithDashes(lines, blocks));
        var kept = ReadInFull(blocks, reread, lines, kind, vocabulary);
        if (kept.Count == 0)
            return written;

        // The refused blocks go back to their first reading. Blocks are read apart from each other, so the
        // others read as before. Asked again all the same: the answer decides what is saved.
        if (kept.Count < blocks.Count)
        {
            reread = read(WithDashes(lines, kept));
            if (ReadInFull(kept, reread, lines, kind, vocabulary).Count < kept.Count)
                return written;
        }

        if (!NothingElseMoved(written, reread, kept, lines.Length))
            return written;

        return new Occurrence([.. reread.Entries.Select(entry => AsWritten(entry, lines))], reread.Routed, ReadsADot: true);
    }

    // The blocks to read again. A block below an employer's own block is left: its lines may be roles at that
    // employer ("Distriktschef · Region Dalarna"). So is one whose employer is a name that may be something else,
    // below a line that may be a heading ("Utbildning och kurser").
    private static List<Block> DottedBlocks(
        CvLine[] lines, Occurrence written, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var blocks = new List<Block>();
        var entries = ByFirstRow(written);
        var isBelowAnUnclearLine = false;
        var isBelowOnlyJobs = true;
        for (var start = 0; start < lines.Length; start++)
        {
            if (IsBlank(lines[start]))
                continue;

            var end = start + 1;
            while (end < lines.Length && !IsBlank(lines[end]))
                end++;

            var own = EntriesOf(start, end, entries);
            if (own.Count > 0 && !own.Any(entry => Builds(entry, kind))
                && ReadHeaders(lines, start, end, kind, vocabulary) is { Count: > 0 } headers)
            {
                if (!headers.Any(header => vocabulary.Dotted.MayNameNoEmployer(
                    header.Role, header.Employer, kind, isBelowAnUnclearLine, isBelowOnlyJobs)))
                {
                    blocks.Add(new Block(start, end, headers));
                }
            }
            else if (IsAnEmployersOwnBlock(lines, start, end, own, kind, vocabulary)
                || (kind == ParsedSectionKind.Experience
                    && (HoldsAnEmployerAndNoRole(lines, start, end, own, vocabulary)
                        || HoldsAnEmployersLine(lines, start, end, own, vocabulary))))
            {
                break;
            }
            else
            {
                var isAJob = IsAJob(lines, start, end, own, kind, vocabulary);
                isBelowOnlyJobs &= isAJob;
                isBelowAnUnclearLine |= IsAnUnreadLine(lines, start, end, own, kind, vocabulary)
                    || (kind == ParsedSectionKind.Experience && !isAJob
                        && lines[start..end].Any(line => DottedHeader.HoldsADate(line.Text)));
            }

            start = end;
        }

        return blocks;
    }

    // An employer with no role: a built entry whose title is the employer ("Exempel AB, Göteborg 2015 – 2023"),
    // or, among the lines of what could not be built, one that names an employer and nothing more, or a dated
    // first line that names one thing and no known role ("Exempel Cars" / "2015 – 2023").
    private static bool IsAnEmployersOwnBlock(
        CvLine[] lines, int start, int end, List<OccurrenceEntry> own, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var built = own.Where(entry => Builds(entry, kind)).ToList();
        if (built.Any(entry => vocabulary.Dotted.HasAnEmployerForTitle(entry.Fields.Title!, entry.Fields.Organization!, kind))
            || own.Any(entry => entry.Fields is { Title: null, Organization: { } organization }
                && !DottedHeader.HoldsADot(organization)
                && (vocabulary.IsOrganisation(organization) || vocabulary.IsSchool(organization))))
        {
            return true;
        }

        var read = built.SelectMany(entry => entry.Entry.Source).Select(line => line.Row).ToHashSet();
        var first = start;
        while (first < end && DatePatterns.IsDateOnlyLine(lines[first].Text.Trim()))
            first++;

        var isDated = lines[start..end].Any(line => DatePatterns.IsDateOnlyLine(line.Text.Trim()))
            || (first < end && DatePatterns.StripTrailingDate(lines[first].Text.Trim()).Length < lines[first].Text.Trim().Length);
        return Enumerable.Range(start, end - start)
            .Where(row => !read.Contains(row))
            .Any(row => vocabulary.Dotted.NamesOnlyAnEmployer(lines[row].Text, isDated && row == first && built.Count == 0, kind));
    }

    // An employer's own block in the forms the field readers take for something else: the period in brackets, in
    // front of the name or inside the line, a place no vocabulary knows ("Exempel AB, Kista") and a line about
    // the company under its name. The block holds an employer, and neither of the first two lines that say
    // something names a known role. The lines are asked, whether or not an entry was built from them.
    private static bool HoldsAnEmployerAndNoRole(
        CvLine[] lines, int start, int end, List<OccurrenceEntry> own, EntryVocabulary vocabulary)
    {
        var texts = lines[start..end].Select(line => line.Text).ToList();
        var header = texts.Where(vocabulary.Dotted.NamesAnything).Take(2).ToList();
        if (header.Any(vocabulary.Dotted.HoldsAKnownRole))
            return false;

        var isDated = texts.Any(DottedHeader.HoldsADate);
        var isParagraph = !isDated && !own.Any(entry => Builds(entry, ParsedSectionKind.Experience));
        if (texts.Any(text => vocabulary.Dotted.HoldsAnEmployer(text, isParagraph)))
            return true;

        // A title that holds a date is no name: such an entry was split inside its period. The title is asked as the header
        // is written, because "Exempel Cars (2015–2023)" over a line about the company is still the employer's own block (#2465).
        return isDated && header.Count > 0 && vocabulary.Dotted.NamesOneThing(header[0]) && own.All(IsNoJobAsWritten);

        bool IsNoJobAsWritten(OccurrenceEntry entry)
        {
            var (title, organization) = SplitTitleOrganization(entry.Entry, vocabulary);
            return !Builds(entry.Fields with { Title = WithoutListMark(title), Organization = WithoutListMark(organization) }, ParsedSectionKind.Experience)
                || DottedHeader.HoldsADate(title!);
        }
    }

    // A block that no entry could be built from holds a line that names an employer and no known role. Without a
    // blank line above it, "Exempel AB, Kista" stands in the block of the dotted job before it.
    private static bool HoldsAnEmployersLine(
        CvLine[] lines, int start, int end, List<OccurrenceEntry> own, EntryVocabulary vocabulary) =>
        !own.Any(entry => Builds(entry, ParsedSectionKind.Experience))
        && lines[start..end].Select(line => line.Text).Any(text =>
            vocabulary.Dotted.HoldsAFieldWrittenAsAnEmployer(text) && !vocabulary.Dotted.HoldsAKnownRole(text));

    // Every entry of the block has a known role for title or, where none could be built, the block is dated and its
    // first line opens with one. "Utbildning till undersköterska" and "Undersköterska" alone may be headings.
    private static bool IsAJob(
        CvLine[] lines, int start, int end, List<OccurrenceEntry> own, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var built = own.Where(entry => Builds(entry, kind)).ToList();
        return built.Count > 0
            ? built.All(entry => vocabulary.Dotted.NamesARole(entry.Fields.Title!, kind))
            : lines[start..end].Any(line => DottedHeader.HoldsADate(line.Text))
                && lines[start..end].Select(line => line.Text).Where(vocabulary.Dotted.NamesAnything).Take(1)
                    .Any(vocabulary.Dotted.OpensWithAKnownRole);
    }

    // A block with no date in it that could not be read, or that was read with no role: a heading the lexicon
    // does not know looks so, with a colon ("Utbildning och kurser:") and without.
    private static bool IsAnUnreadLine(
        CvLine[] lines, int start, int end, List<OccurrenceEntry> own, ParsedSectionKind kind, EntryVocabulary vocabulary) =>
        !lines[start..end].Any(line => DottedHeader.HoldsADate(line.Text))
        && (own.Count == 0
            ? lines[start].Text.TrimEnd().EndsWith(':')
            : own.Any(entry => !Builds(entry, kind) || !vocabulary.Dotted.NamesARole(entry.Fields.Title!, kind)));

    private static ILookup<int, OccurrenceEntry> ByFirstRow(Occurrence occurrence) =>
        occurrence.Entries.Where(entry => entry.Entry.Source.Count > 0).ToLookup(entry => entry.Entry.Source[0].Row);

    private static List<OccurrenceEntry> EntriesOf(int start, int end, ILookup<int, OccurrenceEntry> byFirstRow) =>
        [.. Enumerable.Range(start, end - start).SelectMany(row => byFirstRow[row])];

    // The headers of a block, or null when a line in it is not understood. The date stands at the same place
    // for every header: at its end, on the line below, or on the line above.
    private static List<BlockHeader>? ReadHeaders(
        CvLine[] lines, int start, int end, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var headers = new List<BlockHeader>();
        int? place = null;
        for (var row = start; row < end; row++)
        {
            var text = lines[row].Text.Trim();
            var opens = row;
            string? date = null;
            if (IsDateRow(row))
            {
                date = text;
                row++;
                if (row == end || !DottedHeader.HoldsADot(lines[row].Text))
                    return null;
            }
            else if (!DottedHeader.HoldsADot(text))
            {
                if (MayBeAHeader(text, kind, vocabulary))
                    return null;
                continue;
            }

            if (lines[row].InLabelScope
                || !vocabulary.Dotted.TryRead(lines[row].Text, kind, out var role, out var employer, out var ownDate))
            {
                return null;
            }

            var header = row;
            if (ownDate is not null)
            {
                if (date is not null)
                    return null;
                date = ownDate;
            }
            else if (date is null)
            {
                row++;
                if (row == end || !IsDateRow(row))
                    return null;
                date = lines[row].Text.Trim();
            }

            // Where the date stands: -1 above the header, 0 on it, 1 below it.
            var at = opens < header ? -1 : row - header;
            if ((headers.Count == 0 && opens != start) || (place ?? at) != at)
                return null;

            place = at;
            headers.Add(new BlockHeader(opens, header, role, employer, date));
        }

        return headers;

        bool IsDateRow(int row) => DatePatterns.IsDateOnlyLine(lines[row].Text.Trim());
    }

    // A line that is no header the vocabularies know, and may be one all the same. In a job section it may also be
    // the employer of the roles below it, with a place no vocabulary knows.
    private static bool MayBeAHeader(string line, ParsedSectionKind kind, EntryVocabulary vocabulary) =>
        DottedHeader.HoldsADot(line) || DottedHeader.HoldsADate(line)
        || vocabulary.Dotted.NamesAnEmployer(line) || vocabulary.Dotted.NamesARoleAndItsEmployer(line)
        || (kind == ParsedSectionKind.Experience && vocabulary.Dotted.HoldsAFieldWrittenAsAnEmployer(line));

    private static CvLine[] WithDashes(CvLine[] lines, IReadOnlyList<Block> blocks)
    {
        CvLine[] dashed = [.. lines];
        foreach (var header in blocks.SelectMany(block => block.Headers))
            dashed[header.Row] = lines[header.Row] with { Text = DottedHeader.WithDash(lines[header.Row].Text) };

        return dashed;
    }

    // The blocks read in full. The entries are looked up by row, so the work is one pass over the section.
    private static List<Block> ReadInFull(
        List<Block> blocks, Occurrence reread, CvLine[] lines, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var entries = ByFirstRow(reread);
        return [.. blocks.Where(block => IsReadInFull(block, EntriesOf(block.Start, block.End, entries), lines, kind, vocabulary))];
    }

    // One entry for each header, beginning where the header does, with its two names and exactly the date it
    // is written with ("2020 –" is no "2020"), and every word of the block in a field of one of them. A
    // paragraph below the block is attached to its last entry, and must be no job that could not be read. A
    // line too long to be saved holds the CV back in the first reading, and would be dropped from an entry.
    private static bool IsReadInFull(
        Block block, List<OccurrenceEntry> entries, CvLine[] lines, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        if (entries.Count != block.Headers.Count)
            return false;

        for (var i = 0; i < entries.Count; i++)
        {
            var (opens, _, role, employer, date) = block.Headers[i];
            if (entries[i].Entry.Source[0].Row != opens
                || entries[i].Fields != new EntryReading(role, employer, date)
                || !Builds(entries[i], kind)
                || DescriptionOf(entries[i])?.Split('\n').All(SectionEntry.LineFits) == false
                || entries[i].Entry.Below.Any(paragraph => paragraph.Any(line => MayBeAHeader(line.Text, kind, vocabulary))))
            {
                return false;
            }
        }

        var kept = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var word in entries.SelectMany(entry => Words(
            entry.Fields.Title, entry.Fields.Organization, entry.Fields.Period, DescriptionOf(entry))))
        {
            kept[word] = kept.GetValueOrDefault(word) + 1;
        }

        return Words([.. lines[block.Start..block.End].Select(line => line.Text)])
            .All(word => (kept[word] = kept.GetValueOrDefault(word) - 1) >= 0);
    }

    // The words of the texts, without the punctuation between them.
    private static IEnumerable<string> Words(params string?[] texts)
    {
        foreach (var text in texts)
        {
            var start = -1;
            for (var i = 0; i <= (text?.Length ?? 0); i++)
            {
                if (i < text?.Length && char.IsLetterOrDigit(text[i]))
                {
                    if (start < 0)
                        start = i;
                }
                else if (start >= 0)
                {
                    yield return text![start..i];
                    start = -1;
                }
            }
        }
    }

    // Every entry outside the blocks read again is the one the first reading gave, with the same lines, the
    // same fields and the same paragraphs attached to it.
    private static bool NothingElseMoved(Occurrence written, Occurrence reread, List<Block> blocks, int rows)
    {
        var isReread = new bool[rows];
        foreach (var block in blocks)
            isReread.AsSpan(block.Start, block.End - block.Start).Fill(true);

        return Others(written).SequenceEqual(Others(reread));

        IEnumerable<(EntryReading, string, string)> Others(Occurrence occurrence) =>
            occurrence.Entries
                .Where(entry => entry.Entry.Source.Count == 0 || !isReread[entry.Entry.Source[0].Row])
                .Select(entry => (entry.Fields, string.Join(',', entry.Entry.Source.Select(line => line.Row)), entry.Entry.RawText));
    }

    // The entry with its own lines as the user wrote them. Its fields are already read.
    private static OccurrenceEntry AsWritten(OccurrenceEntry entry, CvLine[] lines) => entry with
    {
        Entry = ToEntry(
            [.. entry.Entry.Source.Select(line => line with { Text = lines[line.Row].Text.Trim() })],
            entry.Entry.Above,
            entry.Entry.Below),
    };

    // An entry that can be built with a middle dot left in a name was split at another separator ("Montör ·
    // Nordprov" at "Göteborg"). The first reading holds such a CV back wherever it holds anything else back,
    // so a dot read elsewhere must not be what saves it.
    private static bool LeavesADotInAName(IReadOnlyList<OccurrenceEntry> entries, ParsedSectionKind kind) =>
        entries.Any(entry => (DottedHeader.HoldsADot(entry.Fields.Title) || DottedHeader.HoldsADot(entry.Fields.Organization))
            && Builds(entry, kind));

    private static bool IsBlank(CvLine line) => string.IsNullOrWhiteSpace(line.Text);

    private static bool Builds(OccurrenceEntry entry, ParsedSectionKind kind) => Builds(entry.Fields, kind);

    private static bool Builds(EntryReading fields, ParsedSectionKind kind)
    {
        var (title, organization, period) = fields;
        return title is not null && organization is not null
            && (kind == ParsedSectionKind.Education
                ? ResumeEntryBuildability.Validate(new Education(organization, title, null, null, period))
                : ResumeEntryBuildability.Validate(new Experience(organization, title, null, null, null, period))).IsSuccess;
    }
}
