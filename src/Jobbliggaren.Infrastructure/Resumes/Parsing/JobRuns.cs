using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The sentences a run of lines opens with above a job's header (#2556). A job's title may end in a full stop too, and
/// nothing in the text tells the two apart, so the lines below must say it: they are taken off only when what is left
/// opens with a role and an employer the vocabularies know.
/// </summary>
internal static class JobRuns
{
    /// <summary>
    /// How many sentences the run opens with above its first job, or null when it opens with none or when one of them
    /// may be that job's own title or header.
    /// </summary>
    internal static int? SentencesAboveTheHeader(
        IReadOnlyList<CvLine> run, string? excludedName, EntryVocabulary vocabulary)
    {
        ArgumentNullException.ThrowIfNull(run);

        return EducationRuns.SentencesAboveTheHeader(run, excludedName, vocabulary) is { } sentences
            && !run.Take(sentences).Any(line => IsANameOrAHeader(line.Text, vocabulary))
            && (DatePatterns.IsDateOnlyLine(run[sentences].Text)
                ? OpensWithAPeriodAndItsJob(run, sentences, vocabulary)
                : AreARoleAndItsEmployer(run[sentences].Text, run[sentences + 1].Text, vocabulary))
                    ? sentences
                    : null;
    }

    // "Personlig assistent." and "Testledare - Exempelskolan." are a title and a header with a stray mark. A school is
    // read as the employer with its mark ("Högskolan i Exempelstad."), and stays one.
    private static bool IsANameOrAHeader(string line, EntryVocabulary vocabulary) =>
        vocabulary.Dotted.NamesARole(WithoutItsMark(line), ParsedSectionKind.Experience)
        || IsAnEmployer(line, vocabulary)
        || DottedHeader.HoldsADot(line)
        || CvLineShapes.TryReadEntryFields(line, out _, out _, out _);

    // "2020 – 2023" over "Testledare - Prov AB". A line that can be split may be the header of the period below it
    // ("Testare, Exempelskolan."), and a header with a date below it has that one.
    private static bool OpensWithAPeriodAndItsJob(IReadOnlyList<CvLine> run, int period, EntryVocabulary vocabulary) =>
        !CvLineShapes.TryReadHeaderFields(WithoutItsMark(run[period - 1].Text), out _, out _, out _)
        && CvLineShapes.TryReadHeaderFields(run[period + 1].Text, out var first, out var second, out _)
        && AreARoleAndItsEmployer(first, second, vocabulary)
        && (period + 2 == run.Count || !EntryBoundaries.IsDated(run[period + 2].Text));

    private static bool AreARoleAndItsEmployer(string first, string second, EntryVocabulary vocabulary) =>
        (vocabulary.Dotted.NamesARole(first, ParsedSectionKind.Experience) && IsAnEmployer(second, vocabulary))
        || (IsAnEmployer(first, vocabulary) && vocabulary.Dotted.NamesARole(second, ParsedSectionKind.Experience));

    // The name alone or with its town.
    private static bool IsAnEmployer(string text, EntryVocabulary vocabulary) =>
        vocabulary.EmployerFirst.NamesOneOrganisation(text) || vocabulary.IsEmployerLine(text);

    private static string WithoutItsMark(string line) => line.Trim().TrimEnd('.', '!', '?');
}
