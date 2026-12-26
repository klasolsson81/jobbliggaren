using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

// The second reading of a section (#2574, ADR 0193 amendment 2026-12-26). The first reading knows no
// middle dot, and an entry it can build is never read again. Only where an entry cannot be built, and
// its run holds a line DottedHeader knows both sides of beside a date, is the section read once more
// with that dot written as the dash. So a dotted header reads as " - " does and never in a way of its
// own, and the second reading is kept for a run only when every entry in it holds.
internal sealed partial class HeadingDrivenResumeSegmenter
{
    // One occurrence of a typed heading, read: its entries, and the lines set aside beside them.
    private readonly record struct Occurrence(
        IReadOnlyList<OccurrenceEntry> Entries, IReadOnlyList<ParsedSectionEntry> Routed);

    private static Occurrence ReadWithDots(
        IReadOnlyList<CvLine> body, ParsedSectionKind kind, EntryVocabulary vocabulary,
        Func<IReadOnlyList<CvLine>, Occurrence> read)
    {
        if (!body.Any(line => DottedHeader.HoldsADot(line.Text)))
            return read(body);

        CvLine[] lines = [.. body.Select((line, row) => line with { Row = row })];
        var written = read(lines);
        var runs = RunOfEachRow(lines);
        var dotted = DottedRows(lines, runs, written, kind, vocabulary);
        if (dotted.Count == 0)
            return written;

        var reread = read(WithDashes(lines, dotted));
        var refused = RefusedRuns();
        if (refused.Count > 0)
        {
            dotted.RemoveWhere(row => refused.Contains(runs[row]));
            if (dotted.Count == 0)
                return written;

            // A run that does not hold keeps its first reading. Runs are read apart from each other, so the
            // others hold as before. Asked again all the same: the answer decides what is saved.
            reread = read(WithDashes(lines, dotted));
            if (RefusedRuns().Count > 0)
                return written;
        }

        // A paragraph between two runs belongs to an entry beside it, also when that entry is in another run.
        if (!StandsUnmoved(Built(written.Entries, kind), reread.Entries))
            return written;

        return reread with { Entries = [.. reread.Entries.Select(entry => AsWritten(entry, lines))] };

        HashSet<int> RefusedRuns()
        {
            var before = ByRun(written);
            var after = ByRun(reread);
            return [.. dotted.GroupBy(row => runs[row])
                .Where(run => !SecondReadingHolds(
                    before[run.Key], after[run.Key], [.. run], lines, kind, vocabulary))
                .Select(run => run.Key)];
        }

        ILookup<int, OccurrenceEntry> ByRun(Occurrence occurrence) =>
            occurrence.Entries.Where(entry => entry.Entry.Source.Count > 0).ToLookup(entry => runs[FirstRow(entry)]);
    }

    private static int FirstRow(OccurrenceEntry entry) => entry.Entry.Source[0].Row;

    // The number of the blank-line run each row stands in.
    private static int[] RunOfEachRow(CvLine[] lines)
    {
        var runs = new int[lines.Length];
        var run = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i].Text.AsSpan().Trim().Length == 0)
                run++;
            runs[i] = run;
        }

        return runs;
    }

    // The lines to read again: both sides known, beside a date, in a run with an entry that cannot be
    // built, and in no entry that can.
    private static HashSet<int> DottedRows(
        CvLine[] lines, int[] runs, Occurrence written, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var open = new HashSet<int>();
        var settled = new HashSet<int>();
        foreach (var entry in written.Entries)
        {
            if (Builds(entry, kind))
                settled.UnionWith(entry.Entry.Source.Select(line => line.Row));
            else if (entry.Entry.Source.Count > 0)
                open.Add(runs[FirstRow(entry)]);
        }

        var rows = new HashSet<int>();
        if (open.Count == 0)
            return rows;

        for (var i = 0; i < lines.Length; i++)
        {
            if (open.Contains(runs[i]) && !settled.Contains(i) && !lines[i].InLabelScope
                && vocabulary.Dotted.TryRead(lines[i].Text, kind, out _, out _)
                && DateStandsBeside(lines, i))
            {
                rows.Add(i);
            }
        }

        return rows;
    }

    private static bool DateStandsBeside(CvLine[] lines, int row)
    {
        var text = lines[row].Text.Trim();
        return DatePatterns.StripTrailingDate(text).Length < text.Length
            || (row > 0 && IsDateRow(lines[row - 1]))
            || (row + 1 < lines.Length && IsDateRow(lines[row + 1]));

        static bool IsDateRow(CvLine line) => line.Text.Trim() is { Length: > 0 } text && DatePatterns.IsDateOnlyLine(text);
    }

    private static CvLine[] WithDashes(CvLine[] lines, HashSet<int> rows) =>
        [.. lines.Select(line => rows.Contains(line.Row) ? line with { Text = DottedHeader.WithDash(line.Text) } : line)];

    // The run's second reading stands when nothing the first one built has moved, every line read again
    // is in an entry, and every new entry can be built, has one period and that period is read. An entry
    // with two periods has taken in the one below it, and a date that no field holds would leave the CV.
    private static bool SecondReadingHolds(
        IEnumerable<OccurrenceEntry> written, IEnumerable<OccurrenceEntry> reread, HashSet<int> dotted, CvLine[] lines,
        ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var built = Built(written, kind);
        if (!StandsUnmoved(built, reread))
            return false;

        var added = reread.Where(entry => !built[FirstRow(entry)].Any(before => IsSame(before, entry))).ToList();
        return dotted.IsSubsetOf(added.SelectMany(entry => entry.Entry.Source.Select(line => line.Row)))
            && added.All(entry => Builds(entry, kind)
                && entry.Fields.Period is not null
                && entry.Periods <= 1
                && HoldsTheSidesOfItsDot(entry, dotted, lines, kind, vocabulary));
    }

    // The entries that can be built, by their first row. No line is in two entries, so the row names the entry.
    private static ILookup<int, OccurrenceEntry> Built(IEnumerable<OccurrenceEntry> entries, ParsedSectionKind kind) =>
        entries.Where(entry => Builds(entry, kind)).ToLookup(FirstRow);

    private static bool StandsUnmoved(ILookup<int, OccurrenceEntry> built, IEnumerable<OccurrenceEntry> reread)
    {
        var after = reread.Where(entry => entry.Entry.Source.Count > 0).ToLookup(FirstRow);
        return built.All(entries => entries.All(entry => after[entries.Key].Any(again => IsSame(entry, again))));
    }

    // The same lines, the same fields and the same paragraphs attached to it.
    private static bool IsSame(OccurrenceEntry one, OccurrenceEntry other) =>
        one.Fields == other.Fields
        && one.Entry.Source.Select(line => line.Row).SequenceEqual(other.Entry.Source.Select(line => line.Row))
        && string.Equals(one.Entry.RawText, other.Entry.RawText, StringComparison.Ordinal);

    // An entry holds at most one line read again: its header, whose two sides are its fields. A second one
    // is the header of an entry it has taken in.
    private static bool HoldsTheSidesOfItsDot(
        OccurrenceEntry entry, HashSet<int> dotted, CvLine[] lines, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var source = entry.Entry.Source;
        var read = source.Count(line => dotted.Contains(line.Row));
        if (read == 0)
            return true;

        var header = source[EntryHeader.LineIndex(entry.Entry.Lines)].Row;
        return read == 1 && dotted.Contains(header)
            && vocabulary.Dotted.TryRead(lines[header].Text, kind, out var role, out var employer)
            && string.Equals(entry.Fields.Title, role, StringComparison.Ordinal)
            && string.Equals(entry.Fields.Organization, employer, StringComparison.Ordinal);
    }

    // The entry with its own lines as the user wrote them. Its fields and its period are already read.
    private static OccurrenceEntry AsWritten(OccurrenceEntry entry, CvLine[] lines) => entry with
    {
        Entry = ToEntry(
            [.. entry.Entry.Source.Select(line => line with { Text = lines[line.Row].Text.Trim() })],
            entry.Entry.Above,
            entry.Entry.Below),
    };

    private static bool Builds(OccurrenceEntry entry, ParsedSectionKind kind)
    {
        var (title, organization, period) = entry.Fields;
        return title is not null && organization is not null
            && (kind == ParsedSectionKind.Education
                ? ResumeEntryBuildability.Validate(new Education(organization, title, null, null, period))
                : ResumeEntryBuildability.Validate(new Experience(organization, title, null, null, null, period))).IsSuccess;
    }
}
