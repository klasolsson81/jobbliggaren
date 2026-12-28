using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

// Which lines an entry's names and description are read from (#2465, ADR 0193): as written, or with its period last on the
// header line (EntryHeader.WithPeriodLast).
internal sealed partial class HeadingDrivenResumeSegmenter
{
    // An entry's names, the lines they are read from, and the names its lines give as they are written.
    private readonly record struct HeaderReading(
        EntryReading Fields, IReadOnlyList<string> Lines, EntryReading AsWritten, bool HasItsPeriodMoved);

    /// <summary>
    /// The lines with the period moved are read only when the entry can be saved with the names they give, or cannot be saved
    /// with either reading, so an entry that can be saved as it is written still can.
    /// </summary>
    private static HeaderReading ReadFields(Entry entry, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var period = ExtractPeriod(entry, vocabulary);
        var asWritten = Read(entry.Lines);
        var moved = EntryHeader.WithPeriodLast(entry.Lines, period);
        if (moved.SequenceEqual(entry.Lines))
            return new HeaderReading(asWritten, entry.Lines, asWritten, HasItsPeriodMoved: false);

        var withPeriodLast = Read(moved);
        return (Builds(withPeriodLast, kind)
                ? withPeriodLast == asWritten || !IsNamedByItsPlaceAlone(withPeriodLast, asWritten, moved, kind, vocabulary)
                : !Builds(asWritten, kind))
            ? new HeaderReading(withPeriodLast, moved, asWritten, HasItsPeriodMoved: true)
            : new HeaderReading(asWritten, entry.Lines, asWritten, HasItsPeriodMoved: false);

        EntryReading Read(IReadOnlyList<string> lines)
        {
            var (title, organization) = SplitTitleOrganization(entry with { Lines = lines }, vocabulary);
            return new EntryReading(WithoutListMark(title), WithoutListMark(organization), period);
        }
    }

    // Without the brackets the field readers take a line for a name because of where it stands. Here that is not enough,
    // since the line was text, or the names were right, while the brackets were there.
    private static bool IsNamedByItsPlaceAlone(
        EntryReading fields, EntryReading asWritten, IReadOnlyList<string> moved, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var (title, organization) = (fields.Title!, fields.Organization!);

        // "2010-2013, Provgymnasiet, Göteborg" names a school and its town, and "Testledare, heltid" no employer.
        if (vocabulary.EmployerFirst.IsPlace(organization) || char.IsLower(organization[0]))
            return true;

        // The names would change places: "Exempeluniversitetet, Juridiska institutionen (2010-2013)" has its school as it is
        // written, and "Exempeluniversitetet (2012-2015): Göteborg - Civilekonom" its degree.
        if (organization == asWritten.Title || (title == asWritten.Organization && vocabulary.EmployerFirst.IsEmployerAlone(title)))
            return true;

        // "2010-2013, Provgymnasiet, Kista", "2015-2018, Exempels kommun, Socialförvaltningen" and "2015-2018, Restaurang Provet på
        // Söder": all that follows the period is the employer or the school, and is right as it is written. So is "2020-2023,
        // Provhuset" over another employer.
        if (asWritten is { Title: { } period, Organization: not null }
            && period.Trim('(', ')') == fields.Period
            && !IsARole(title)
            && !IsARole(organization))
        {
            return true;
        }

        // "Montör · Exempel AB" says more than one thing. A dot left in either name also keeps every dotted entry of the CV from
        // being read (LeavesADotInAName).
        if (DottedHeader.HoldsADot(title) || DottedHeader.HoldsADot(organization))
            return true;

        if (moved.Count < 2)
            return false;

        // "(2020 - 2023)" over "Ansvarade för drift - Azure och nätverk.", a sentence.
        if (DatePatterns.IsDateOnlyLine(moved[0]))
            return CvLineShapes.EndsInSentenceMark(moved[1].Trim()) && !vocabulary.EmployerFirst.IsEmployerAlone(organization);

        // "Exempel AB (2020 - 2023)" over "Ansvarade för kundkontakter", and "Testledare (2020 - 2023): Exempel AB" over "Testledare".
        if (IsTheRoleBelowItsEmployer(fields, moved))
            return !IsARole(title) || organization.Contains(':', StringComparison.Ordinal);

        // Both names stand on the header line, and it was not read whole as the role over the line below it: "Konsult,
        // Testledare" over "Heltid, Göteborg" and "(2020 - 2023)".
        if (CvLineShapes.TryReadEntryFields(moved[0], out _, out _, out _))
            return title == WithoutListMark(moved[0].Trim());

        // "Frilansfotograf (2020 - 2023)" over "Fotograferade bröllop för Exempel AB" or "Heltid, Göteborg", and "Exempel AB" over
        // another employer. As written, "Testledare (2020-2023)" has its employer on the line below it already.
        return organization != asWritten.Organization
            && (!vocabulary.EmployerFirst.IsEmployerAlone(organization)
                || vocabulary.EmployerFirst.IsEmployerAlone(title)
                || title.Contains(':', StringComparison.Ordinal)
                || organization.Contains(':', StringComparison.Ordinal)
                || HoldsASmallWordBeforeAName(organization));

        bool IsARole(string field) => vocabulary.Dotted.NamesARole(field, kind);

        // "Samarbetade med Exempel AB", and not "Prov och Söner AB", "Exempel ek. för." or "Exempels kommun, Göteborg".
        static bool HoldsASmallWordBeforeAName(string field)
        {
            var words = field.Split(',')[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            return words.Zip(words.Skip(1)).Any(pair =>
                char.IsLower(pair.First[0]) && char.IsUpper(pair.Second[0]) && pair.First != "och");
        }
    }

    // "Exempel AB, 2015 - 2023" over "Testledare 2019 - 2023": the names come from the two lines, and not both from the first.
    private static bool IsTheRoleBelowItsEmployer(EntryReading fields, IReadOnlyList<string> lines) =>
        lines.Count > 1
        && fields.Title == DatePatterns.StripTrailingDate(lines[1].Trim()).Trim()
        && fields.Organization == WithoutListMark(DatePatterns.StripTrailingDate(lines[0].Trim()).Trim());

    /// <summary>The employer or school of the entry these lines give, and whether its names are read with its period moved, or
    /// null when that entry has not both its names or cannot be saved (#2465).</summary>
    internal static (string Employer, bool HasItsPeriodMoved)? EmployerOfASavedEntry(
        IReadOnlyList<CvLine> source, ParsedSectionKind kind, EntryVocabulary vocabulary)
    {
        var header = ReadFields(ToEntry(source), kind, vocabulary);
        return Builds(header.Fields, kind) ? (header.Fields.Organization!, header.HasItsPeriodMoved) : null;
    }

    private static string? DescriptionOf(OccurrenceEntry entry)
    {
        var (fields, lines, _, hasItsPeriodMoved) = entry.Header;
        return EntryDescription.Text(
            string.Join('\n', lines), fields.Title, fields.Organization, [.. entry.Entry.Above, .. SecondDate()], entry.Entry.BelowTexts);

        // "Testledare 2019 - 2023" under "Exempel AB (2015 - 2023)" (#2465): the role's own date is no field, and was in the
        // description as long as the line was.
        IEnumerable<string> SecondDate() =>
            hasItsPeriodMoved && IsTheRoleBelowItsEmployer(fields, lines)
            && EntryHeader.WithoutSeparator(lines[1].Trim()[fields.Title!.Length..]) is { Length: > 0 } date && date != fields.Period
                ? [date]
                : [];
    }
}
