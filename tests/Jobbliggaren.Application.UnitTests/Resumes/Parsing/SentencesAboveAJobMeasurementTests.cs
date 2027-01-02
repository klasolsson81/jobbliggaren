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
/// #2556, ADR 0193: how many invented CVs with sentences above a job's title are saved better and worse than before
/// <see cref="JobRuns"/>. Each CV is read twice, as it is and with a semicolon for the full stop at the end of a line. A
/// semicolon ends no sentence, so the second reading stands for the one the CV had before the rule. It is this code's own
/// reading and not the earlier code's. On 2026-12-28 the two were compared for every CV here and were the same. That does not
/// hold for a line that names an organisation and ends in a full stop. A field counts on its own: a title or an employer that
/// stood right beside its period and no longer does is worse, whatever else is won. The counts say nothing about a layout that
/// is not generated here, among others a middle dot elsewhere than in a job's header, an education in another form or a Word list.
/// </summary>
public class SentencesAboveAJobMeasurementTests
{
    // Every CV, for the numbers in the ADR: 1. Here every 17th of the 136 080. Both answers stand below.
    private const int Every = 17;

    private readonly HeadingDrivenResumeSegmenter _segmenter = CvParsingLexiconFixture.Segmenter();

    private static readonly string[][] Above =
    [
        [],
        ["Ledde testarbetet."],
        ["Ledde testarbetet.", "Skrev rapporter varje vecka."],
        ["Arbetade på lagret och i kassan."],
        ["Ledde testarbetet, skrev rapporter."],
        ["Ledde testarbetet i två projekt"],
    ];

    // Two plain titles, of which the vocabulary knows the first, and five that end in a full stop themselves.
    private static readonly string[] Titles =
    [
        "Testledare", "Dataövningsansvarig", "Personlig assistent.", "Ansvarig för test och kvalitet.", "Butiksbiträde, kassa m.m.",
        "Testledare vid Exempelskolan.", "Butiksbiträde m.m.",
    ];

    // Five the vocabularies know, two of them with a town the field reader does not keep, and four they do not.
    private static readonly string[] Employers =
    [
        "Prov AB", "Prov AB, Göteborg", "Exempels kommun", "Exempel Cars", "Nordprov, Malmö", "Kommunen", "Exempelskolan.",
        "Prov AB - Göteborg", "Prov AB | Göteborg",
    ];

    // A job's lines, "T" for its title, "O" for its employer and "P" for its period. The first is the job with the sentences
    // above it, the second the other jobs when they are written in another way.
    private static readonly (string Own, string Others)[] Headers =
    [
        ("T/O/P", ""), ("T/O P", ""), ("T/P/O", ""), ("T P/O", ""), ("P/T/O", ""), ("O/T/P", ""), ("O P/T", ""),
        ("T, O/P", ""), ("T - O/P", ""), ("T - O P", ""), ("T · O/P", ""), ("P/T - O", ""), ("P/T, O", ""),
        ("T/O/Stockholm/P", ""), ("T/Stockholm/O/P", ""), ("T/O/Hemtjänsten/P", ""), ("T/Hemtjänsten/O/P", ""),
        ("T/P", ""), ("T/P", "T, O/P"),

        // A town below a header under its period, a second role, and jobs that are not all written in the same way.
        ("P/T - O/Stockholm", ""), ("T/O/Säljare/P", ""), ("T/Säljare/O/P", ""),
        ("T/P", "T, O P"), ("T/P", "T, O/Stockholm/P"), ("T/P", "T, O/(P)"),
        ("T/O/P", "T/P"), ("O/T/P", "T/P"), ("T/O/P", "T/O/Stockholm/P"), ("O/T/P", "T/O/Stockholm/P"), ("T/O/P", "T, O/P"),
    ];

    // The first job, and one with a job above it.
    private static readonly int[] Places = [0, 1];

    private static readonly bool[] EitherWay = [true, false];

    private static readonly string[] Texts = ["", "Testade system.", "Testade system, Prov AB"];

    private sealed record Job(string Title, string Employer, string Period);

    private sealed record Cv(Job[] Jobs, string[] Lines);

    [Fact]
    public void Promote_ACvWithSentencesAboveAJob_IsSavedAsCounted()
    {
        string[] every = [
            "CVs: 136080",
            "right fields before: 344117",
            "right fields now: 346035",
            "CVs with more right fields: 924",
            "CVs with a right field lost: 45",
            "CVs with a wrong field more: 293",
            "CVs with a word lost: 0",
            // Counts entries only. A job kept as text has no period field, so the 153 below cannot lose one.
            "CVs with a period lost: 0",
            "held back before or now: 0",
            "every job was text, some are jobs now: 153",
            "some were jobs, every job is text now: 0",
        ];
        string[] every17th = [
            "CVs: 8005",
            "right fields before: 20229",
            "right fields now: 20340",
            "CVs with more right fields: 50",
            "CVs with a right field lost: 3",
            "CVs with a wrong field more: 10",
            "CVs with a word lost: 0",
            "CVs with a period lost: 0",
            "held back before or now: 0",
            "every job was text, some are jobs now: 9",
            "some were jobs, every job is text now: 0",
        ];

        Measure(Cvs().Where((_, i) => i % Every == 0)).ShouldBe(Every == 1 ? every : every17th);
    }

    private List<string> Measure(IEnumerable<Cv> cvs)
    {
        var read = cvs.AsParallel().Select(cv => (Cv: cv, Was: Before(cv), Now: Promote(cv.Lines))).ToList();
        (int Won, int Lost) Fields((Cv Cv, ResumeContent? Was, ResumeContent? Now) r)
        {
            var was = RightFields(r.Cv, r.Was);
            var now = RightFields(r.Cv, r.Now);
            return (now.Count(field => !was.Contains(field)), was.Count(field => !now.Contains(field)));
        }

        var fields = read.ConvertAll(Fields);
        return
        [
            $"CVs: {read.Count}",
            $"right fields before: {read.Sum(r => RightFields(r.Cv, r.Was).Count)}",
            $"right fields now: {read.Sum(r => RightFields(r.Cv, r.Now).Count)}",
            $"CVs with more right fields: {fields.Count(f => f.Won > 0 && f.Lost == 0)}",
            $"CVs with a right field lost: {fields.Count(f => f.Lost > 0)}",
            $"CVs with a wrong field more: {read.Count(r => WrongFields(r.Cv, r.Now) > WrongFields(r.Cv, r.Was))}",
            $"CVs with a word lost: {read.Count(r => LosesAWord(r.Cv, r.Was, r.Now))}",
            $"CVs with a period lost: {read.Count(r => PeriodsLost(r.Cv, r.Now) > (r.Was is null ? 0 : PeriodsLost(r.Cv, r.Was)))}",
            $"held back before or now: {read.Count(r => r.Was is null || r.Now is null)}",
            $"every job was text, some are jobs now: {read.Count(r => r.Was?.Experiences.Count == 0 && r.Now?.Experiences.Count > 0)}",
            $"some were jobs, every job is text now: {read.Count(r => r.Was?.Experiences.Count > 0 && r.Now?.Experiences.Count == 0)}",
        ];
    }

    private static IEnumerable<Cv> Cvs() =>
        from above in Above
        from title in Titles
        from employer in Employers
        from header in Headers
        from place in Places
        from blank in EitherWay
        from text in Texts
        select Write(above, title, employer, header, place, blank, text);

    private static Cv Write(
        string[] above, string title, string employer, (string Own, string Others) header, int place, bool blank, string text)
    {
        Job[] jobs =
        [
            new("Testledare", "Prov AB", "2017 – 2020"),
            new("Butiksbiträde", "Butik Exempel AB", "2014 – 2017"),
            new("Lagerarbetare", "Testlagret AB", "2011 – 2014"),
        ];
        jobs[place] = jobs[place] with { Title = title, Employer = employer };

        List<string> lines = ["Test Exempelsson", "test@example.com", "", "ARBETSLIVSERFARENHET", ""];
        for (var i = 0; i < jobs.Length; i++)
        {
            if (i > 0 && blank)
                lines.Add("");
            if (i == place)
                lines.AddRange(above);

            var form = i == place || header.Others.Length == 0 ? header.Own : header.Others;
            lines.AddRange(form.Split('/').Select(line => string.Concat(line.Select(c => c switch
            {
                'T' => jobs[i].Title,
                'O' => jobs[i].Employer,
                'P' => jobs[i].Period,
                _ => c.ToString(),
            }))));
            if (text.Length > 0)
                lines.Add(text);
        }

        lines.AddRange(["", "UTBILDNING", "", "Gymnasieexamen, Exempelskolan", "2008 – 2011", "", "KOMPETENSER", "", "Excel"]);
        return new Cv(jobs, [.. lines]);
    }

    // A line of one word is no sentence with either mark, and as a title it is read by its mark.
    private ResumeContent? Before(Cv cv) =>
        Promote([.. cv.Lines.Select(line => line.EndsWith('.') && line.Contains(' ') ? line[..^1] + ";" : line)]);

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

    private static string AsWritten(string field) => field.Replace(';', '.');

    private static HashSet<(string Period, bool IsTitle)> RightFields(Cv cv, ResumeContent? saved)
    {
        if (saved is null)
            return [];

        return
        [
            .. from job in cv.Jobs
               from isTitle in EitherWay
               where saved.Experiences.Any(e => e.RawPeriod == job.Period
                   && AsWritten(isTitle ? e.Role : e.Company) == (isTitle ? job.Title : job.Employer))
               select (job.Period, isTitle),
        ];
    }

    private static int WrongFields(Cv cv, ResumeContent? saved) =>
        saved is null ? 0 : (saved.Experiences.Count * 2) - RightFields(cv, saved).Count;

    // Every word that a saved CV held is still in it. The mark between a title and its employer is no word.
    private static bool LosesAWord(Cv cv, ResumeContent? was, ResumeContent? now)
    {
        if (was is null || now is null)
            return false;

        var (before, after) = (AllText(was), AllText(now));
        return cv.Lines.SelectMany(line => line.Split(' ', ',')).Where(word => word is not ("-" or "·")).Distinct()
            .Any(word => before.Contains(word, StringComparison.Ordinal) && !after.Contains(word, StringComparison.Ordinal));
    }

    // The jobs of a saved CV whose period stands in no job. One that is held back has lost none.
    private static int PeriodsLost(Cv cv, ResumeContent? saved) =>
        saved is null ? 0 : cv.Jobs.Count(job => saved.Experiences.All(e => e.RawPeriod != job.Period));

    private static string AllText(ResumeContent content) => AsWritten(string.Join('\n',
    [
        .. content.Experiences.Select(e => $"{e.Role}\n{e.Company}\n{e.RawPeriod}\n{e.Description}"),
        .. content.Sections.SelectMany(s => s.Entries).Select(e => $"{e.Title}\n{string.Join('\n', e.Lines)}"),
    ]));
}
