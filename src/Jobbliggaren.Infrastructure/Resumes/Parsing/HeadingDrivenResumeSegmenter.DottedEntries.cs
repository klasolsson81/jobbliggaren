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
    private readonly record struct Block(int Start, int End, IReadOnlyList<BlockHeader> Headers)
    {
        public bool Holds(OccurrenceEntry entry) => FirstRow(entry) >= Start && FirstRow(entry) < End;
    }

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
        var kept = blocks.Where(block => IsReadInFull(block, reread, lines, kind, vocabulary)).ToList();
        if (kept.Count == 0)
            return written;

        // The refused blocks go back to their first reading. Blocks are read apart from each other, so the
        // others read as before. Asked again all the same: the answer decides what is saved.
        if (kept.Count < blocks.Count)
        {
            reread = read(WithDashes(lines, kept));
            if (!kept.All(block => IsReadInFull(block, reread, lines, kind, vocabulary)))
                return written;
        }

        if (!NothingElseMoved(written, reread, kept))
            return written;

        return new Occurrence([.. reread.Entries.Select(entry => AsWritten(entry, lines))], reread.Routed, ReadsADot: true);
    }

    // The blocks to read again. A block below an employer's own block that could not be built is left: its
    // lines may be roles at that employer ("Distriktschef · Region Dalarna").
    private static List<Block> DottedBlocks(
        CvLine[] lines, Occurrence written, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var blocks = new List<Block>();
        var entries = written.Entries.Where(entry => entry.Entry.Source.Count > 0).ToLookup(FirstRow);
        for (var start = 0; start < lines.Length; start++)
        {
            if (IsBlank(lines[start]))
                continue;

            var end = start + 1;
            while (end < lines.Length && !IsBlank(lines[end]))
                end++;

            var own = Enumerable.Range(start, end - start).SelectMany(row => entries[row]).ToList();
            if (own.Any(entry => IsAnEmployerAlone(entry, kind, vocabulary)))
                break;

            if (own.Count > 0 && !own.Any(entry => Builds(entry, kind))
                && ReadHeaders(lines, start, end, kind, vocabulary) is { Count: > 0 } headers)
            {
                blocks.Add(new Block(start, end, headers));
            }

            start = end;
        }

        return blocks;
    }

    private static bool IsAnEmployerAlone(OccurrenceEntry entry, ParsedSectionKind kind, EntryVocabulary vocabulary) =>
        entry.Fields is { Title: null, Organization: { } organization }
        && !Builds(entry, kind)
        && !DottedHeader.HoldsADot(organization)
        && (vocabulary.IsOrganisation(organization) || vocabulary.IsSchool(organization));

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
                if (MayBeAHeader(text, vocabulary))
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

    // A line that is no header the vocabularies know, and may be one all the same.
    private static bool MayBeAHeader(string line, EntryVocabulary vocabulary) =>
        DottedHeader.HoldsADot(line) || DottedHeader.HoldsADate(line) || vocabulary.Dotted.NamesAnEmployer(line);

    private static CvLine[] WithDashes(CvLine[] lines, IReadOnlyList<Block> blocks)
    {
        CvLine[] dashed = [.. lines];
        foreach (var header in blocks.SelectMany(block => block.Headers))
            dashed[header.Row] = lines[header.Row] with { Text = DottedHeader.WithDash(lines[header.Row].Text) };

        return dashed;
    }

    // One entry for each header, beginning where the header does, with its two names and exactly the date it
    // is written with ("2020 –" is no "2020"), and every word of the block in a field of one of them. A
    // paragraph below the block is attached to its last entry, and must be no job that could not be read.
    private static bool IsReadInFull(
        Block block, Occurrence reread, CvLine[] lines, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var entries = reread.Entries.Where(entry => entry.Entry.Source.Count > 0 && block.Holds(entry)).ToList();
        if (entries.Count != block.Headers.Count)
            return false;

        for (var i = 0; i < entries.Count; i++)
        {
            var (opens, _, role, employer, date) = block.Headers[i];
            if (FirstRow(entries[i]) != opens
                || entries[i].Fields != new EntryReading(role, employer, date)
                || !Builds(entries[i], kind)
                || entries[i].Entry.Below.Any(paragraph => paragraph.Any(line => MayBeAHeader(line.Text, vocabulary))))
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
    private static bool NothingElseMoved(Occurrence written, Occurrence reread, IReadOnlyList<Block> blocks)
    {
        return Others(written).SequenceEqual(Others(reread));

        IEnumerable<(EntryReading, string, string)> Others(Occurrence occurrence) =>
            occurrence.Entries
                .Where(entry => entry.Entry.Source.Count == 0 || !blocks.Any(block => block.Holds(entry)))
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

    private static int FirstRow(OccurrenceEntry entry) => entry.Entry.Source[0].Row;

    private static bool IsBlank(CvLine line) => string.IsNullOrWhiteSpace(line.Text);

    private static bool Builds(OccurrenceEntry entry, ParsedSectionKind kind)
    {
        var (title, organization, period) = entry.Fields;
        return title is not null && organization is not null
            && (kind == ParsedSectionKind.Education
                ? ResumeEntryBuildability.Validate(new Education(organization, title, null, null, period))
                : ResumeEntryBuildability.Validate(new Experience(organization, title, null, null, null, period))).IsSuccess;
    }
}
