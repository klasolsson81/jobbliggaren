using System.Diagnostics.CodeAnalysis;
using Jobbliggaren.Domain.Resumes.Parsing;

namespace Jobbliggaren.Infrastructure.Resumes.Parsing;

/// <summary>
/// The sentences a run of lines opens with above a job's header (#2556). A job's title may end in a full stop too, and
/// nothing in the text tells the two apart, so the lines below must say it: they are taken off only when what is left
/// opens with a role and an employer the vocabularies know, and the field reader gives the job those two names.
/// </summary>
internal static class JobRuns
{
    // The role, the employer and the period.
    private const int LinesOfAHeader = 3;

    /// <summary>
    /// How many sentences the run opens with above its first job, or null when it opens with none or when one of them
    /// may be that job's own title or header. <paramref name="isCut"/> says that the jobs below are cut apart, as in a
    /// section of one run; elsewhere the run is one job. A section that is read for its middle dots is left as it is: it
    /// is read twice, and the two readings are weighed against each other for the whole CV.
    /// </summary>
    internal static int? SentencesAboveTheHeader(
        IReadOnlyList<CvLine> run, string? excludedName, EntryVocabulary vocabulary, bool isCut)
    {
        ArgumentNullException.ThrowIfNull(run);

        if (run is [{ Row: >= 0 }, ..]
            || EducationRuns.SentencesAboveTheHeader(run, excludedName, vocabulary) is not { } sentences
            || run.Take(sentences).Any(line => IsANameOrAHeader(line.Text, vocabulary)))
        {
            return null;
        }

        CvLine[] below = [.. run.Skip(sentences)];
        IReadOnlyList<IReadOnlyList<CvLine>> jobs =
            isCut && EntryBoundaries.Split(below, excludedName, vocabulary) is { } split ? split.Entries : [below];
        return TryReadNames(run[sentences - 1].Text, jobs, vocabulary, out var role, out var employer)
            && HeadingDrivenResumeSegmenter.NamesOfTheEntry(jobs[0], vocabulary) == (role, employer)
                ? sentences
                : null;
    }

    // "Personlig assistent." and "Testledare - Exempelskolan." are a title and a header with a stray mark, and so is a
    // line that opens with a role: "Butiksbiträde m.m.", "Testledare vid Exempelskolan.". So may a sentence, which then stays
    // where it is. A school is read as the employer with its mark ("Högskolan i Exempelstad."), and stays one. A middle dot
    // is asked for because a CV whose dots cannot be read is read once more as it stands.
    private static bool IsANameOrAHeader(string line, EntryVocabulary vocabulary) =>
        vocabulary.Dotted.OpensWithAnOccupation(WithoutItsMark(line))
        || vocabulary.Dotted.NamesARole(WithoutItsMark(line), ParsedSectionKind.Experience)
        || IsAnEmployer(line, vocabulary)
        || DottedHeader.HoldsADot(line)
        || CvLineShapes.TryReadEntryFields(line, out _, out _, out _);

    // The first job's role and employer, on a line each or, below a period, on one line.
    private static bool TryReadNames(
        string sentence, IReadOnlyList<IReadOnlyList<CvLine>> jobs, EntryVocabulary vocabulary,
        [NotNullWhen(true)] out string? role, [NotNullWhen(true)] out string? employer)
    {
        role = employer = null;
        if (jobs[0] is not [var top, var below, ..] || !jobs.All(HoldsItsPeriodWhole))
            return false;

        if (!DatePatterns.IsDateOnlyLine(top.Text))
        {
            // A second period in a job is that of a job which was not cut from it, and would be in no field and no text.
            return !jobs.Any(job => job.Skip(LinesOfAHeader).Any(line => IsAPeriod(line.Text)))
                && AreARoleAndItsEmployer(top.Text, below.Text, vocabulary, out role, out employer);
        }

        return PeriodsStandAboveTheirJobs(sentence, jobs)
            && CvLineShapes.TryReadHeaderFields(below.Text, out var first, out var second, out _)
            && AreARoleAndItsEmployer(first, second, vocabulary, out role, out employer);
    }

    // "2020 – 2023" over "Testledare - Prov AB". The sentence may be the header of the period below it ("Testare,
    // Exempelskolan."), and then each job's date is the one below it. So the sentence must not split into two fields, the
    // next period must not stand directly below the first header, and no job may hold a second date DottedHeader sees: it
    // is that job's own, or that of a job which was not cut from it. "Nuvarande" and "Sommaren 14" are none.
    private static bool PeriodsStandAboveTheirJobs(string sentence, IReadOnlyList<IReadOnlyList<CvLine>> jobs) =>
        !CvLineShapes.TryReadHeaderFields(WithoutItsMark(sentence), out _, out _, out _)
        && (jobs.Count == 1 || jobs[0].Count > 2)
        && !jobs.Any(job => job.Skip(1).Any(line => DottedHeader.HoldsADate(line.Text)));

    private static bool AreARoleAndItsEmployer(
        string first, string second, EntryVocabulary vocabulary,
        [NotNullWhen(true)] out string? role, [NotNullWhen(true)] out string? employer)
    {
        (role, employer) = IsAnEmployer(second, vocabulary) ? (first, second) : (second, first);
        return vocabulary.Dotted.NamesARole(role, ParsedSectionKind.Experience) && IsAnEmployer(employer, vocabulary);
    }

    // The line that dates a job is left out of its text, also when the stored period is only a part of it ("2017 – 2020
    // (vikariat)") or none of it ("2017/08 – 2020/06"). The rest would be in no field.
    private static bool HoldsItsPeriodWhole(IReadOnlyList<CvLine> job) =>
        job.Select(line => line.Text.Trim()).FirstOrDefault(DatePatterns.IsDateOnlyLine) is not { } line
        || DatePatterns.DateRange().Match(line).Length == line.Length;

    // The lines EntryDescription leaves out of a job's text ("2014 – 2017", "2014 till 2017").
    private static bool IsAPeriod(string line) =>
        DatePatterns.IsDateOnlyLine(line) || PeriodParser.TryParse(line, out _, out _, out _);

    // The name alone or with its town.
    private static bool IsAnEmployer(string text, EntryVocabulary vocabulary) =>
        vocabulary.EmployerFirst.NamesOneOrganisation(text) || vocabulary.IsEmployerLine(text);

    private static string WithoutItsMark(string line) => line.Trim().TrimEnd('.', '!', '?');
}
