using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

// The jobs whose employer stands first and is known to no vocabulary (#2556): "Exempel Cars - Testledare", or "Exempel
// Cars" above "Testledare". EmployerFirstHeader reads the order where both names are known. Here only the role is, so the
// lines around it and the other jobs of the section must not speak against it. It moves no entry boundary.
internal sealed partial class HeadingDrivenResumeSegmenter
{
    private static IReadOnlyList<OccurrenceEntry> WithEmployersFirst(
        IReadOnlyList<OccurrenceEntry> jobs, EntryVocabulary vocabulary)
    {
        var read = jobs.Select(job => EmployerFirst(job, vocabulary)).ToList();
        return read.TrueForAll(fields => fields is null) || jobs.Any(job => IsWrittenRoleFirst(job, vocabulary))
            ? jobs
            : [.. jobs.Select((job, i) => read[i] is { } fields ? job with { Fields = fields } : job)];
    }

    // The job's names with the employer first, or null where its lines do not say so.
    private static EntryReading? EmployerFirst(OccurrenceEntry job, EntryVocabulary vocabulary)
    {
        if (job.Fields is not { Title: { } first, Organization: { } second }
            || EntryBoundaries.IsProseLine(first)
            || vocabulary.OpensWithAnEmploymentForm(first)
            || vocabulary.Dotted.OpensOrEndsAsARole(first))
        {
            return null;
        }

        var lines = job.Entry.Lines;
        var header = EntryHeader.LineIndex(lines);
        if (JoinsARoleToItsWorkplace(lines[header]))
            return null;

        var employerLine = DatePatterns.StripTrailingDate(lines[header].Trim()).Trim();
        var role = WithoutRange(second);
        if (vocabulary.Dotted.NamesARole(role, ParsedSectionKind.Experience))
        {
            var isStacked = CvLineShapes.WithoutLeadMarker(employerLine) == first;
            return HasItsPeriodBeside(lines, isStacked ? header + 1 : header)
                && !(isStacked && IsBulletLine(lines[header]))
                ? job.Fields with { Title = role, Organization = first }
                : null;
        }

        // "Exempel Cars, Göteborg" above "Testledare". A list item is no line of a stacked header, here or above.
        // Nor is a Word list item that is read as the job's text.
        if (header + 1 >= lines.Count
            || IsBulletLine(lines[header])
            || (job.Entry.Source.Count > header + 1 && job.Entry.Source[header + 1].IsListText)
            || !vocabulary.EmployerFirst.IsPlace(second))
        {
            return null;
        }

        role = WithoutRange(lines[header + 1]);
        return vocabulary.Dotted.NamesARole(role, ParsedSectionKind.Experience) && HasItsPeriodBeside(lines, header + 1)
            ? job.Fields with { Title = role, Organization = employerLine }
            : null;
    }

    // The period stands on the role's line, above it, or alone on the line below. A name between the two may be the
    // employer ("Dataövningsansvarig" / "Testledare" / "Exempel Cars" / period), and the first name is then a title.
    private static bool HasItsPeriodBeside(IReadOnlyList<string> lines, int role) =>
        lines.Take(role + 1).Any(line => DatePatterns.StripTrailingDate(line.Trim()).Length < line.Trim().Length)
        || (role + 1 < lines.Count && DatePatterns.IsDateOnlyLine(lines[role + 1]));

    private static string WithoutRange(string text) =>
        DatePatterns.TryStripTrailingDateRange(text.Trim(), out var name) ? name.Trim() : text.Trim();

    // "Ansvarig hos Testledarna": the word between them says which one is the workplace.
    private static bool JoinsARoleToItsWorkplace(string line) =>
        CvLineShapes.TryReadEntryFields(line, out _, out _, out var separator) && CvLineShapes.NamesWorkplace(separator);

    // "Testledare - Exempel Cars": a section writes its jobs in one order, so a known role in front of another name
    // says that the first name of the others is a title too ("Dataövningsansvarig - Testledare").
    private static bool IsWrittenRoleFirst(OccurrenceEntry job, EntryVocabulary vocabulary) =>
        job.Fields is { Title: { } title, Organization: { } organization }
        && vocabulary.Dotted.NamesARole(title, ParsedSectionKind.Experience)
        && job.Entry.Text.IndexOf(title, StringComparison.Ordinal) is >= 0 and var at
        && at < job.Entry.Text.IndexOf(organization, StringComparison.Ordinal);
}
