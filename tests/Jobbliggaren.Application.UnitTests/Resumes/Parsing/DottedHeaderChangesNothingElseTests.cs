using System.Text.Json;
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
/// Runs alone. The measurement takes every core for some twenty seconds, and beside it a test that waits on
/// a clock runs out of time.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DottedHeaderMeasurement
{
    public const string Name = "DottedHeaderMeasurement";
}

/// <summary>
/// #2574: the measurement PR 2591 rests on. Every generated CV is read with the middle dot and without it,
/// and saved as the import saves it. A CV saved without the dot must keep every entry and every word, and an
/// entry the dot gives must hold the title, the employer and the period that were written. Every CV is invented.
/// </summary>
[Collection(DottedHeaderMeasurement.Name)]
public class DottedHeaderChangesNothingElseTests
{
    private sealed record Written(string Title, string Organization, string Period);

    // The lines a header has above or below it, and the entries a reader would find in them.
    private sealed record Block(string[] Lines, Written[] Entries);

    // Placements are the written entries that are right only as text: an occupation at a company is no education.
    private sealed record Cv(string Kind, string Text, Written[] Entries, int Placements);

    private sealed record Saved(List<(Written Entry, string Description)> Entries, Dictionary<string, int> Words);

    private static readonly (string Title, string Organization)[][] JobNames =
    [
        [("Montör", "Exempel AB"), ("Testledare", "Provbolaget AB"), ("Receptionist", "Exempels kommun")],
        [("Montör", "Exempel AB"), ("Testledare", "Nordprov"), ("Receptionist", "Provgruppen")],
        [("Undersköterska", "Region Skåne"), ("Montör", "Nordprov"), ("Testledare", "Exempel AB")],
        [("Butiksbiträde", "Exempel Cars"), ("Testledare", "Nordprov"), ("Lagerarbetare", "Prov Logistik")],
    ];

    private const string Company = "Exempel AB";

    private static readonly (string Title, string Organization)[][] SchoolNames =
    [
        [("Kandidatexamen", "Exempeluniversitetet"), ("Civilingenjör", "Exempels tekniska högskola"), ("Masterexamen i historia", "Exempels universitet")],
        [("Webbutvecklare", Company), ("Kandidatexamen", "Exempeluniversitetet"), ("Gymnasieexamen", "Exempelgymnasiet")],
    ];

    // The period as written, and what stands beside it: the rest of a date, or a note behind it.
    private static readonly string[][] Periods =
    [
        ["2020 – 2023", "2016 – 2020", "2012 – 2016"],
        ["jan 2020 – dec 2023", "aug 2016 – jan 2020", "maj 2012 – juni 2016"],
        ["2020 – nu", "2016 – 2020", "2012 – 2016"],
        ["2020 –", "2016 – 2020", "2012 – 2016"],
        ["2020", "2018", "2015"],
        ["juni 2020", "2018", "2012 – 2016"],
        ["sommaren 2020", "2016 – 2020", "VT 2015"],
        ["06/2020", "2016 – 2020", "ht-15"],
        ["2020 – 2023 (vikariat)", "2016 – 2020", "2012 – 2016 (deltid)"],
    ];

    private static readonly (string Name, Func<string, string, string, string[]> Lines)[] Headers =
    [
        ("role · employer / period", (t, o, p) => [$"{t} · {o}", p]),
        ("role · employer period", (t, o, p) => [$"{t} · {o} {p}"]),
        ("period / role · employer", (t, o, p) => [p, $"{t} · {o}"]),
        ("employer · role / period", (t, o, p) => [$"{o} · {t}", p]),
        ("employer · role period", (t, o, p) => [$"{o} · {t} {p}"]),
        ("period / employer · role", (t, o, p) => [p, $"{o} · {t}"]),
        ("• role · employer period", (t, o, p) => [$"• {t} · {o} {p}"]),
        ("role · employer, town / period", (t, o, p) => [$"{t} · {o}, Göteborg", p]),
        ("role · employer, town period", (t, o, p) => [$"{t} · {o}, Göteborg {p}"]),
        ("role · employer · town / period", (t, o, p) => [$"{t} · {o} · Göteborg", p]),
        ("role · employer (heltid) / period", (t, o, p) => [$"{t} · {o} (heltid)", p]),
        ("role · heltid period / employer", (t, o, p) => [$"{t} · Heltid {p}", o]),
        ("role / employer · heltid / period", (t, o, p) => [t, $"{o} · Heltid", p]),
        ("role, employer / period", (t, o, p) => [$"{t}, {o}", p]),
        ("role - employer period", (t, o, p) => [$"{t} - {o} {p}"]),
        ("role / employer / period", (t, o, p) => [t, o, p]),
    ];

    // The lines under each header, and the entries of their own that some of them are.
    private static readonly (string Name, Block[] Blocks)[] Bodies =
    [
        ("none", [Text(), Text(), Text()]),
        ("sentence", [Text("Skötte driften av två linjer."), Text("Ledde arbetet i gruppen."), Text("Bokade möten.")]),
        ("unmarked", [Text("Skötte kassan", "Packade varor"), Text("Skrev rapporter"), Text("Höll möten")]),
        ("range in a sentence", [Text("Ledde budgeten för 2019 – 2021 och följde upp den."), Text("Skrev rapporter."), Text("Tog fram planen 2013 – 2014.")]),
        ("dated items", [Text("• Skötte driften", "• Ledde ombyggnaden 2020 – 2021"), Text("• Bokade möten"), Text("• Bytte system 2013")]),
        ("dotted list", [Text("Skötte driften.", "Excel · SAP"), Text("Ledde arbetet.", "Java · SQL"), Text("Bokade möten.")]),
        ("label", [Text("Skötte driften.", "Verktyg: Excel · SAP"), Text("Ledde arbetet."), Text("Bokade möten.")]),
        ("a customer", [Text("Skötte kassan", "Levererade till Kunden AB"), Text("Ledde arbetet."), Text("Bokade möten.")]),
        ("a comma line with a range", [Text("Skötte driften.", "Ansvarig under ombyggnaden, Göteborg 2020 – 2021"), Text("Ledde arbetet."), Text("Bokade möten.")]),
        ("a job dated with a month", [new(["Skötte driften.", "Elektriker · Beta AB", "juni 2018", "Drog kabel."], [new("Elektriker", "Beta AB", "juni 2018")]), Text("Ledde arbetet."), Text("Bokade möten.")]),
        ("a job dated with a year", [new(["Skötte driften.", "Elektriker · Provhuset 2018"], [new("Elektriker", "Provhuset", "2018")]), Text("Ledde arbetet."), Text("Bokade möten.")]),
        ("a list of jobs", [new(["• Elektriker · Provhuset 2016 – 2018", "• Snickare · Provboden 2014 – 2016"], [new("Elektriker", "Provhuset", "2016 – 2018"), new("Snickare", "Provboden", "2014 – 2016")]), Text(), Text()]),
    ];

    // What stands above the entries: nothing, an entry main reads, or an employer's own block that the
    // roles below it belong to.
    private static readonly (string Name, Block Block)[] Above =
    [
        ("nothing", Text()),
        ("a job", new(["Snickare, Gamma AB", "2023 – 2024", "Byggde kök.", ""], [new("Snickare", "Gamma AB", "2023 – 2024")])),
        ("an employer's block", new(["Gamma AB, Göteborg", "2012 – 2024", ""], [])),
        ("a sentence", new(["Jag har arbetat i tio år.", ""], [])),
    ];

    private readonly HeadingDrivenResumeSegmenter _with = CvParsingLexiconFixture.Segmenter();

    private readonly HeadingDrivenResumeSegmenter _without =
        new(CvParsingLexiconFixture.Load(), CvPlaceLexiconLoader.Load()) { ReadsDottedHeaders = false };

    [Fact]
    public void NoSavedCvLosesAnEntryOrAWord_AndEveryEntryTheDotGivesIsTheOneThatWasWritten()
    {
        var results = Cvs().AsParallel().Select(cv => (Cv: cv, Answer: Compare(cv))).ToList();

        // The number of each fault, with three examples of it.
        results.Where(result => result.Answer.Fault is not null).GroupBy(result => result.Answer.Fault)
            .Select(fault => $"{fault.Count()} × {fault.Key}: "
                + string.Join("\n¦ ", fault.Take(3).Select(result => $"[{result.Cv.Kind}] {result.Cv.Text.ReplaceLineEndings("⏎")}")))
            .ShouldBeEmpty();

        // Exact, so that a layout that starts or stops being read shows.
        results.GroupBy(result => result.Answer.Outcome).OrderBy(outcome => outcome.Key, StringComparer.Ordinal)
            .Select(outcome => $"{outcome.Key}: {outcome.Count()}")
            .ShouldBe(
            [
                "held back by both: 21810",
                "held back without the dot, saved in full: 394",
                "held back without the dot, saved in part: 3316",
                "saved by both, entries gained: 1980",
                "saved by both, unchanged: 55444",
            ]);
    }

    // A Word paragraph is one line and has no length limit of its own. Reading this one takes well under a
    // second, and asking about every tail of it (a place at the end of the degree) takes minutes.
    [Fact(Timeout = 20_000)]
    public async Task AParagraphLongerThanAnyField_IsReadInOnePassWithoutTheDot()
    {
        var text = "Utbildning\nKandidatexamen " + string.Concat(Enumerable.Repeat("a ", 400_000))
            + "· Exempels universitet\n2015 – 2018";

        var (with, without) = await Task.Run(
            () => (_with.Segment(text).Content, _without.Segment(text).Content), TestContext.Current.CancellationToken);

        JsonSerializer.Serialize(with).ShouldBe(JsonSerializer.Serialize(without));
    }

    private (string Outcome, string? Fault) Compare(Cv cv)
    {
        var before = Save(cv.Text, _without);
        var after = Save(cv.Text, _with);
        if (after is null)
            return before is null ? ("held back by both", null) : ("saved without the dot, held back with it", "held back");

        // An entry main reads is main's, right or wrong. In a CV that was held back every entry counts.
        var known = before?.Entries.Select(entry => entry.Entry).ToList() ?? [];
        var gained = after.Entries.Where(entry => !known.Remove(entry.Entry)).ToList();
        var fault =
            known.Count > 0 ? "an entry is lost"
            : before?.Words.Any(word => after.Words.GetValueOrDefault(word.Key) < word.Value) == true ? "a word is lost"
            : before is null && Words([cv.Text]).Any(word => after.Words.GetValueOrDefault(word.Key) < word.Value) ? "a written word is lost"
            : gained.Any(entry => !cv.Entries.Contains(entry.Entry)) ? "a field is not what was written"
            : gained.Any(entry => cv.Entries.Any(other => entry.Description.Contains(other.Title, StringComparison.Ordinal)
                && entry.Description.Contains(other.Organization, StringComparison.Ordinal))) ? "a job stands in another job's text"
            : null;

        var outcome = before is not null
            ? gained.Count == 0 ? "saved by both, unchanged" : "saved by both, entries gained"
            : cv.Placements == 0 && cv.Entries.All(entry => gained.Any(other => other.Entry == entry)) ? "held back without the dot, saved in full"
            : "held back without the dot, saved in part";
        return (outcome, fault);
    }

    // The gate the import saves through, and what the saved CV holds.
    private static Saved? Save(string text, HeadingDrivenResumeSegmenter segmenter)
    {
        var result = segmenter.Segment(text);
        var parsed = ParsedResume.Create(
            JobSeekerId.New(), "cv.docx", "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            result.DetectedLanguage, result.Content, text, result.Confidence, PersonnummerScanOutcome.None, [],
            FakeDateTimeProvider.Default).Value;
        if (AutoPromoteGate.Evaluate(parsed, "CV", parsed.JobSeekerId, FakeDateTimeProvider.Default)
            is not AutoPromoteGateVerdict.Promotable { Resume: var resume })
        {
            return null;
        }

        var content = resume.MasterVersion.Content;
        List<(Written, string)> entries =
        [
            .. content.Experiences.Select(job => (new Written(job.Role, job.Company, job.RawPeriod ?? ""), job.Description ?? "")),
            .. content.Educations.Select(edu => (new Written(edu.Degree, edu.Institution, edu.RawPeriod ?? ""), edu.Description ?? "")),
        ];
        return new Saved(entries, Words(
        [
            .. entries.SelectMany(entry => new[] { entry.Item1.Title, entry.Item1.Organization, entry.Item1.Period, entry.Item2 }),
            .. content.Sections.SelectMany(section => section.Entries.SelectMany(entry => entry.Lines.Prepend(entry.Title ?? ""))),
            .. content.Skills.Select(skill => skill.Name),
            content.Summary, content.Preamble,
            // Neither is in an entry, and both readings hold the same.
            Contact, "Arbetslivserfarenhet Utbildning Kompetenser",
        ]));
    }

    private const string Contact = "Test Exempelsson test@example.com";

    private static readonly char[] Between = [' ', '\n', ',', '·', '•', '-', '–', ':', '.', '(', ')', '@', '/'];

    private static Dictionary<string, int> Words(IEnumerable<string?> texts) =>
        texts.SelectMany(text => (text ?? "").Split(Between, StringSplitOptions.RemoveEmptyEntries))
            .GroupBy(word => word, StringComparer.Ordinal)
            .ToDictionary(word => word.Key, word => word.Count(), StringComparer.Ordinal);

    private static Block Text(params string[] lines) => new(lines, []);

    private static readonly bool[] Blank = [true, false];

    private static IEnumerable<Cv> Cvs() =>
        from section in new[] { (IsEducation: false, Sets: JobNames), (IsEducation: true, Sets: SchoolNames) }
        from names in section.Sets
        from header in Headers
        from periods in Periods
        from body in Bodies
        from above in Above
        from blank in Blank
        select Build($"{header.Name} | {body.Name} | {above.Name}", section.IsEducation, names, header.Lines, periods, body.Blocks, above.Block, blank);

    private static Cv Build(
        string kind, bool isEducation, (string Title, string Organization)[] names, Func<string, string, string, string[]> header,
        string[] periods, Block[] bodies, Block above, bool blank)
    {
        List<string> lines = [.. above.Lines];
        List<Written> entries = [.. above.Entries];
        for (var i = 0; i < names.Length; i++)
        {
            lines.AddRange(header(names[i].Title, names[i].Organization, periods[i]));
            lines.AddRange(bodies[i].Lines);
            if (blank)
                lines.Add("");
            if (!IsPlacement(names[i]))
                entries.Add(new Written(names[i].Title, names[i].Organization, periods[i]));
            entries.AddRange(bodies[i].Entries);
        }

        var job = new Written("Svetsare", "Omega AB", "2008 – 2010");
        var education = new Written("Gymnasieexamen", "Exempelskolan", "2005 – 2008");
        string[] jobs = isEducation ? ["Svetsare, Omega AB", "2008 – 2010"] : [.. lines];
        string[] educations = isEducation ? [.. lines] : ["Gymnasieexamen, Exempelskolan", "2005 – 2008"];
        return new Cv(
            kind,
            string.Join('\n', ["Test Exempelsson", "test@example.com", "", "Arbetslivserfarenhet", .. jobs, "", "Utbildning", .. educations, "", "Kompetenser", "Excel"]),
            [.. entries, isEducation ? job : education],
            names.Count(IsPlacement));

        bool IsPlacement((string Title, string Organization) name) => isEducation && name.Organization == Company;
    }
}
