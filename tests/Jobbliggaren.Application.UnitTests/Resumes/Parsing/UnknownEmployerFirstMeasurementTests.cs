using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556, ADR 0193: how many invented CVs are saved better and worse than before a known role below or beside an employer no
/// vocabulary knows is read as the title. Each CV is read twice, as it is and with another last letter in the roles the rule
/// can move ("Testledarx"). No vocabulary knows that word, so the second reading is the one the CV had before the rule.
/// Each title and each employer counts on its own.
/// </summary>
[Collection(DottedHeaderMeasurement.Name)]
public class UnknownEmployerFirstMeasurementTests
{
    // Every CV, for the numbers in the ADR: 1. Here every 31st of them. Both answers stand below.
    private const int Every = 31;

    private readonly HeadingDrivenResumeSegmenter _segmenter = CvParsingLexiconFixture.Segmenter();

    // Two the vocabulary knows and six it does not.
    private static readonly string[] Titles =
    [
        "Testledare", "Vikarierande testledare", "Dataövningsansvarig", "Ansvarig för test", "Praktikant", "Teamledare i kassan",
        "Ansvarig, kassa", "Testarbetsledare",
    ];

    // Two the vocabularies know and six they do not.
    private static readonly string[] Employers =
    [
        "Prov AB", "Exempels kommun", "Exempel Cars", "Nordprov", "Kommunen", "Snickarna i Exempelby", "Målare Exempelsson",
        "Kocken och Bagaren",
    ];

    // A job's lines: "T" its title, "R" a second role, "O" its employer, "S" the employer's town and "P" its period.
    private static readonly string[] Headers =
    [
        "O/T/P", "O P/T", "P/O/T", "O/T P", "O - T/P", "O, T/P", "O | T/P", "O · T/P", "O - T P", "P/O - T", "P/O, T",
        "O/S/T/P", "O, S/T/P", "O, S P/T", "P/O, S/T", "O/T/S/P", "O/T, S/P",
        "T/O/P", "T P/O", "P/T/O", "T/O P", "T/P/O", "T - O/P", "T, O/P", "T | O/P", "T · O/P", "T på O/P", "P/T, O", "T - O P",
        "T/S/O/P", "T, S/O/P",
        "T/R/O/P", "O/T/R/P", "T - R/O/P", "T, R/O P",
        "T/R/P", "T, R/P", "T - R/P", "T P/R", "T/P", "O/P",
    ];

    private static readonly bool[] EitherWay = [true, false];

    // The other jobs: at employers the vocabularies know, at employers they do not, and none.
    private static readonly (string Title, string Employer)[][] Others =
    [
        [("Butiksbiträde", "Butik Exempel AB"), ("Lagerarbetare", "Testlagret AB")],
        [("Butiksbiträde", "Exempelbutiken"), ("Lagerarbetare", "Provlagret")],
        [],
    ];

    private sealed record Job(string? Title, string? Employer, string Period);

    private sealed record Cv(Job[] Jobs, string[] Lines, string[] LinesBefore);

    [Fact]
    public void Promote_ACvWithAnEmployerNoVocabularyKnows_IsSavedAsCounted()
    {
        string[] every =
        [
            "CVs: 104960",
            "right fields before: 242064",
            "right fields now: 290576",
            "CVs with more right fields: 13170",
            "CVs with a right field lost: 832",
            "of them with an employer written in every job: 0",
            "CVs with a word lost: 0",
            "saved before, held back now: 0",
            "held back before, saved now: 0",
        ];
        string[] every31st =
        [
            "CVs: 3386",
            "right fields before: 7821",
            "right fields now: 9394",
            "CVs with more right fields: 425",
            "CVs with a right field lost: 25",
            "of them with an employer written in every job: 0",
            "CVs with a word lost: 0",
            "saved before, held back now: 0",
            "held back before, saved now: 0",
        ];

        Measure(Cvs().Where((_, i) => i % Every == 0)).ShouldBe(Every == 1 ? every : every31st);
    }

    private List<string> Measure(IEnumerable<Cv> cvs)
    {
        var read = cvs.AsParallel().Select(cv => (Cv: cv, Was: Promote(cv.LinesBefore), Now: Promote(cv.Lines))).ToList();
        var fields = read.ConvertAll(r => (r.Cv, Was: RightFields(r.Cv, r.Was), Now: RightFields(r.Cv, r.Now)));
        var lost = fields.Where(f => f.Was.Any(field => !f.Now.Contains(field))).ToList();
        return
        [
            $"CVs: {read.Count}",
            $"right fields before: {fields.Sum(f => f.Was.Count)}",
            $"right fields now: {fields.Sum(f => f.Now.Count)}",
            $"CVs with more right fields: {fields.Count(f => f.Now.Any(field => !f.Was.Contains(field)))}",
            $"CVs with a right field lost: {lost.Count}",
            $"of them with an employer written in every job: {lost.Count(f => f.Cv.Jobs.All(job => job.Employer is not null))}",
            $"CVs with a word lost: {read.Count(r => LosesAWord(r.Cv, r.Was, r.Now))}",
            $"saved before, held back now: {read.Count(r => r.Was is not null && r.Now is null)}",
            $"held back before, saved now: {read.Count(r => r.Was is null && r.Now is not null)}",
        ];
    }

    private static IEnumerable<Cv> Cvs() =>
        from header in Headers
        from title in Titles
        from employer in Employers
        from others in Others
        from isFirst in EitherWay
        where isFirst || others.Length > 0
        from hasBlankLines in EitherWay
        from hasASentence in EitherWay
        from hasText in EitherWay
        select Write(header, title, employer, others, isFirst, hasBlankLines, hasASentence, hasText);

    // The other jobs are written in the same way, or as "T/O/P" where the header has no such pair.
    private static Cv Write(
        string header, string title, string employer, (string Title, string Employer)[] others,
        bool isFirst, bool hasBlankLines, bool hasASentence, bool hasText)
    {
        var otherHeader = header.Contains('R') || !header.Contains('O') || !header.Contains('T') ? "T/O/P" : header;
        List<(string Title, string Employer, string Header)> written = [.. others.Select(other => (other.Title, other.Employer, otherHeader))];
        written.Insert(isFirst ? 0 : 1, (title, employer, header));

        string[] periods = ["2017 – 2020", "2014 – 2017", "2011 – 2014"];
        List<string> lines = ["Test Exempelsson", "test@example.com", "", "ARBETSLIVSERFARENHET", ""];
        var before = lines.ToList();
        var jobs = new List<Job>();
        for (var i = 0; i < written.Count; i++)
        {
            var job = written[i];
            if (i > 0 && hasBlankLines)
                Add("");
            if (hasASentence && job.Header == header && job.Title == title)
                Add("Ledde testarbetet.");

            var isMoved = job.Header == "O, S P/T"
                || !(job.Employer.EndsWith(" AB", StringComparison.Ordinal) || job.Employer.EndsWith(" kommun", StringComparison.Ordinal));
            foreach (var line in job.Header.Split('/'))
            {
                lines.Add(Fill(line, job.Title, "Säljare"));
                before.Add(Fill(line, isMoved ? NoRole(job.Title) : job.Title, NoRole("Säljare")));
            }

            if (hasText)
                Add("Testade system.");
            jobs.Add(new Job(
                job.Header.Contains('T') ? job.Title : null, job.Header.Contains('O') ? job.Employer : null, periods[i]));

            string Fill(string line, string role, string second) => string.Concat(line.Select(c => c switch
            {
                'T' => role,
                'R' => second,
                'O' => job.Employer,
                'S' => "Stockholm",
                'P' => periods[i],
                _ => c.ToString(),
            }));
        }

        string[] end = ["", "UTBILDNING", "", "Gymnasieexamen, Exempelskolan", "2008 – 2011", "", "KOMPETENSER", "", "Excel"];
        return new Cv([.. jobs], [.. lines, .. end], [.. before, .. end]);

        void Add(string line)
        {
            lines.Add(line);
            before.Add(line);
        }
    }

    private static string NoRole(string title) => title.EndsWith('e') ? title[..^1] + "x" : title;

    private static string AsWritten(string text) =>
        text.Replace("arx", "are", StringComparison.Ordinal).Replace("ädx", "äde", StringComparison.Ordinal);

    private ResumeContent? Promote(string[] lines)
    {
        var text = string.Join('\n', lines);
        var read = _segmenter.Segment(text);
        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            read.DetectedLanguage, read.Content, text, read.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;

        return AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            is AutoPromoteGateVerdict.Promotable { Resume: var resume } ? resume.MasterVersion.Content : null;
    }

    // The employer with its town is right too.
    private static HashSet<(string Period, bool IsTitle)> RightFields(Cv cv, ResumeContent? saved)
    {
        if (saved is null)
            return [];

        return
        [
            .. from job in cv.Jobs
               from isTitle in EitherWay
               where saved.Experiences.Any(e => e.RawPeriod == job.Period
                   && (isTitle ? AsWritten(e.Role) == job.Title : e.Company == job.Employer || e.Company == $"{job.Employer}, Stockholm"))
               select (job.Period, isTitle),
        ];
    }

    // Every word that a saved CV held is still in it. The marks between two names and "på" are in no field.
    private static bool LosesAWord(Cv cv, ResumeContent? was, ResumeContent? now)
    {
        if (was is null || now is null)
            return false;

        var (before, after) = (AsWritten(AllText(was)), AllText(now));
        return cv.Lines.SelectMany(line => line.Split(' ', ',')).Where(word => word is not ("-" or "·" or "|" or "på")).Distinct()
            .Any(word => before.Contains(word, StringComparison.Ordinal) && !after.Contains(word, StringComparison.Ordinal));
    }

    private static string AllText(ResumeContent content) => string.Join('\n',
    [
        .. content.Experiences.Select(e => $"{e.Role}\n{e.Company}\n{e.RawPeriod}\n{e.Description}"),
        .. content.Sections.SelectMany(s => s.Entries).Select(e => $"{e.Title}\n{string.Join('\n', e.Lines)}"),
    ]);
}
