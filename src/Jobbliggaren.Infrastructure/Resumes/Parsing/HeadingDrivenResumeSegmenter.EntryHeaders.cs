using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

// Which lines an entry's names and description are read from (#2465, ADR 0193): as written, or with its period last on the
// header line (EntryHeader.WithPeriodLast).
internal sealed partial class HeadingDrivenResumeSegmenter
{
    /// <summary>
    /// An entry's fields, and the lines they are read from. The lines with the period moved are read only when they give both
    /// names, or when neither reading does, so an entry that can be saved as it is written still can.
    /// </summary>
    private static (EntryReading Fields, IReadOnlyList<string> Lines) ReadFields(
        Entry entry, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var period = ExtractPeriod(entry, vocabulary);
        var asWritten = Read(entry.Lines);
        var moved = EntryHeader.WithPeriodLast(entry.Lines, period);
        if (moved.SequenceEqual(entry.Lines))
            return (asWritten, entry.Lines);

        var withPeriodLast = Read(moved);
        return (HasBothNames(withPeriodLast)
                ? withPeriodLast == asWritten || !IsNamedByItsPlaceAlone(withPeriodLast, asWritten, moved, kind, vocabulary)
                : !HasBothNames(asWritten))
            ? (withPeriodLast, moved)
            : (asWritten, entry.Lines);

        EntryReading Read(IReadOnlyList<string> lines)
        {
            var (title, organization) = SplitTitleOrganization(entry with { Lines = lines }, vocabulary);
            return new EntryReading(WithoutListMark(title), WithoutListMark(organization), period);
        }
    }

    private static bool HasBothNames(EntryReading fields) => fields is { Title: not null, Organization: not null };

    // Without the brackets the field readers take a line for a name because of where it stands. Here that is not enough,
    // since the line was text, or the names were right, while the brackets were there.
    private static bool IsNamedByItsPlaceAlone(
        EntryReading fields, EntryReading asWritten, IReadOnlyList<string> moved, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var (title, organization) = (fields.Title!, fields.Organization!);

        // "2010-2013, Provgymnasiet, Göteborg" names a school and its town, and "Testledare, heltid" no employer.
        if (vocabulary.EmployerFirst.IsPlace(organization) || char.IsLower(organization[0]))
            return true;

        // "Exempeluniversitetet (2020-2023): Göteborg - Civilekonom" gives the degree as it is written, and the town's side without.
        if (HasBothNames(asWritten) && IsARole(asWritten.Title!) && !IsARole(title))
            return true;

        if (moved.Count < 2 || DatePatterns.IsDateOnlyLine(moved[0]))
            return false;

        // "Exempel AB (2020 - 2023)" over "Ansvarade för kundkontakter".
        if (title == TitleBelow(moved))
            return !IsARole(title);

        // Both names stand on the header line, and it was not read whole as the role over the line below it: "Konsult,
        // Testledare" over "Heltid, Göteborg" and "(2020 - 2023)".
        if (CvLineShapes.TryReadEntryFields(moved[0], out _, out _, out _))
            return title == moved[0].Trim();

        // "Frilansfotograf (2020 - 2023)" over "Fotograferade bröllop för Exempel AB" or "Heltid, Göteborg", and "Exempel AB" over
        // another employer. As written, "2020-2023, Provhuset" has its employer on the header, and "Testledare (2020-2023)" on
        // the line below it.
        return organization != asWritten.Organization
            && (!vocabulary.EmployerFirst.IsEmployerAlone(organization)
                || vocabulary.EmployerFirst.IsEmployerAlone(title)
                || (title == asWritten.Organization && !IsARole(title))
                || HoldsAMark(title)
                || HoldsAMark(organization));

        bool IsARole(string field) => vocabulary.Dotted.NamesARole(field, kind);

        // "Testledare: Exempel AB", "Kund: Exempel AB" and "Montör · Exempel AB" say more than one thing.
        static bool HoldsAMark(string field) => field.AsSpan().ContainsAny(':', '·');
    }

    private static string TitleBelow(IReadOnlyList<string> lines) => DatePatterns.StripTrailingDate(lines[1].Trim()).Trim();

    /// <summary>The employer or school of the entry these lines give, and whether its names are read with its period moved, or
    /// null when that entry has not both its names or cannot be saved (#2465).</summary>
    internal static (string Employer, bool HasItsPeriodMoved)? EmployerOfASavedEntry(
        IReadOnlyList<CvLine> source, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var entry = ToEntry(source);
        var (fields, lines) = ReadFields(entry, kind, vocabulary);
        return Builds(fields, kind) ? (fields.Organization!, !ReferenceEquals(lines, entry.Lines)) : null;
    }

    private static string? DescriptionOf(OccurrenceEntry entry)
    {
        var (lines, fields) = (entry.Lines, entry.Fields);
        return EntryDescription.Text(
            string.Join('\n', lines), fields.Title, fields.Organization, [.. entry.Entry.Above, .. SecondDate()], entry.Entry.BelowTexts);

        // "Testledare 2019 - 2023" under "Exempel AB (2015 - 2023)" (#2465): the role's own date is no field, and was in the
        // description as long as the line was.
        IEnumerable<string> SecondDate() =>
            !ReferenceEquals(lines, entry.Entry.Lines) && lines.Count > 1 && fields.Title is { } title && title == TitleBelow(lines)
            && lines[1].Trim()[title.Length..].Trim() is { Length: > 0 } date && date != fields.Period
                ? [date]
                : [];
    }
}
