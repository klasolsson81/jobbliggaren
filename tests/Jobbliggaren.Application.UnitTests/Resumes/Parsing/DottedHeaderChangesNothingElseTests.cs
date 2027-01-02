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
/// Runs alone in this test project. The measurement takes every core for about half a minute, and beside it a test that waits on
/// a clock runs out of time.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DottedHeaderMeasurement
{
    public const string Name = "DottedHeaderMeasurement";
}

/// <summary>
/// #2574: the measurement PR 2591 rests on. Every generated CV is read with the middle dot and without it,
/// and saved as the import saves it. A CV saved without the dot must keep every entry, with its description and
/// in its order, and every word, and an entry the dot gives must hold the title, the employer and the period that were written.
/// A CV where no job or no education has both its names keeps them as text (ADR 0196, amendment 2026-12-28), with
/// every word that was written. Only one with more jobs than are read is held back. Every CV is invented.
/// </summary>
[Collection(DottedHeaderMeasurement.Name)]
public class DottedHeaderChangesNothingElseTests
{
    private sealed record Written(string Title, string Organization, string Period);

    // The lines a header has above or below it, and the entries a reader would find in them.
    private sealed record Block(string[] Lines, Written[] Entries);

    // What stands above the entries, and which of the names below it are then right only as text: roles at the
    // employer the block names, or studies under a job heading.
    private sealed record Over(string Name, Block Block, Func<string, bool> MakesText);

    // Placements are the written entries that are right only as text: an occupation at a company is no education.
    private sealed record Cv(string Kind, string Text, Written[] Entries, int Placements);

    // KindIsText: every job, or every education, that was read is saved as text. Text: each heading and line of it.
    private sealed record Saved(List<(Written Entry, string Description)> Entries, List<string> Text, Dictionary<string, int> Words, bool KindIsText);

    private static readonly (string Title, string Organization)[][] JobNames =
    [
        [("Montör", "Exempel AB"), ("Testledare", "Provbolaget AB"), ("Receptionist", "Exempels kommun")],
        [("Montör", "Exempel AB"), ("Testledare", "Nordprov"), ("Receptionist", "Provgruppen")],
        [("Undersköterska", "Region Skåne"), ("Montör", "Nordprov"), ("Testledare", "Exempel AB")],
        [("Butiksbiträde", "Exempel Cars"), ("Testledare", "Nordprov"), ("Lagerarbetare", "Prov Logistik")],
    ];

    // Names that may be something else than the employer: a region, a client, a school.
    private static readonly (string Title, string Organization)[][] MoreJobNames =
    [
        [("Distriktschef", "Region Dalarna"), ("Säljare", "Region Dalarna"), ("Testledare", "Nordprov AB")],
        [("Civilingenjör", "Exempels tekniska högskola"), ("Montör", "Exempel AB"), ("Forskningsassistent", "Exempeluniversitetet")],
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

    // A word in front of the employer that is no part of its name.
    private static readonly (string Name, Func<string, string, string, string[]> Lines)[] MoreHeaders =
    [
        ("role · via employer / period", (t, o, p) => [$"{t} · via {o}", p]),
        ("role · role employer period", (t, o, p) => [$"{t} · Butikschef {o} {p}"]),
        ("role · vikarie employer / period", (t, o, p) => [$"{t} · Vikarie {o}", p]),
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
    private static readonly Over[] Above =
    [
        new("nothing", Text(), Nothing),
        new("a job", new(["Snickare, Gamma AB", "2023 – 2024", "Byggde kök.", ""], [new("Snickare", "Gamma AB", "2023 – 2024")]), Nothing),
        new("an employer's block", Text("Gamma AB, Göteborg", "2012 – 2024", ""), All),
        new("a sentence", Text("Jag har arbetat i tio år.", ""), Nothing),
    ];

    private static readonly Over[] MoreAbove =
    [
        new("an employer / period", Text("Gamma AB", "2012 – 2024", ""), All),
        new("an employer period", Text("Gamma AB 2012 – 2024", ""), All),
        new("an employer", Text("Gamma AB", ""), All),
        new("an employer · town / period", Text("Gamma AB · Göteborg", "2012 – 2024", ""), All),
        new("a label and an employer / period", Text("Arbetsgivare: Gamma AB", "2012 – 2024", ""), All),
        new("an employer, town period", Text("Gamma AB, Göteborg 2012 – 2024", ""), All),
        new("an employer, town", Text("Gamma AB, Göteborg", ""), All),
        new("an unknown employer / period", Text("Gamma Cars", "2012 – 2024", ""), All),
        new("an unknown heading", Text("Utbildning och kurser", ""), IsSchool),
        new("an unknown heading with a colon", Text("Utbildning och kurser:", ""), IsSchool),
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
                "a kind is text in both: 30847",
                "a kind is text without the dot, saved in full: 569",
                "a kind is text without the dot, saved in part: 3681",
                "entries in both, entries gained: 1950",
                "entries in both, unchanged: 66885",
                "held back by both: 12",
            ]);
    }

    // A Word paragraph is one line and has no length limit of its own. It takes well under a second as long as
    // nothing asks about every tail of it.
    [Fact(Timeout = 20_000)]
    public Task AParagraphLongerThanAnyField_IsReadInOnePassWithoutTheDot() =>
        ShouldReadInTimeWithoutTheDot("Utbildning\nKandidatexamen " + string.Concat(Enumerable.Repeat("a ", 400_000))
            + "· Exempels universitet\n2015 – 2018", TestContext.Current.CancellationToken);

    // As many blocks as fit in the longest text the extractor gives (1,000,000 characters).
    [Fact(Timeout = 20_000)]
    public Task ASectionOfManyBlocks_IsReadInOnePass() =>
        ShouldReadInTimeWithoutTheDot("Arbetslivserfarenhet\n" + string.Concat(Enumerable.Repeat("Montör · Exempel AB 2020\n\n", 38_000)),
            TestContext.Current.CancellationToken);

    private async Task ShouldReadInTimeWithoutTheDot(string text, CancellationToken cancellationToken)
    {
        var (with, without) = await Task.Run(
            () => (_with.Segment(text).Content, _without.Segment(text).Content), cancellationToken);

        JsonSerializer.Serialize(with).ShouldBe(JsonSerializer.Serialize(without));
    }

    private (string Outcome, string? Fault) Compare(Cv cv)
    {
        var before = Save(cv.Text, _without);
        var after = Save(cv.Text, _with);
        if (before is null || after is null)
            return ("held back by both", before is null && after is null ? null : "held back by one");
        if (after.KindIsText)
        {
            return !before.KindIsText ? ("a kind becomes text", "a kind becomes text")
                : ("a kind is text in both",
                    !before.Entries.SequenceEqual(after.Entries) ? "an entry of the other kind is lost, changed or moved"
                    : !before.Text.SequenceEqual(after.Text) ? "the text is not the same"
                    : LosesAWrittenWord(before) || LosesAWrittenWord(after) ? "a written word is lost" : null);
        }

        // An entry main reads is main's, right or wrong. In a CV where a kind was text every entry counts.
        var known = new Queue<(Written Entry, string Description)>(before.KindIsText ? [] : before.Entries);
        List<(Written Entry, string Description)> gained = [];
        foreach (var entry in after.Entries)
        {
            if (known.TryPeek(out var next) && next == entry)
                known.Dequeue();
            else
                gained.Add(entry);
        }

        var fault =
            known.Count > 0 ? "an entry is lost, changed or moved"
            : !before.KindIsText && before.Words.Any(word => after.Words.GetValueOrDefault(word.Key) < word.Value) ? "a word is lost"
            : before.KindIsText && (LosesAWrittenWord(before) || LosesAWrittenWord(after)) ? "a written word is lost"
            : gained.Any(entry => !cv.Entries.Contains(entry.Entry)) ? "a field is not what was written"
            : gained.Any(entry => cv.Entries.Any(other => entry.Description.Contains(other.Title, StringComparison.Ordinal)
                && entry.Description.Contains(other.Organization, StringComparison.Ordinal))) ? "a job stands in another job's text"
            : null;

        var outcome = !before.KindIsText
            ? gained.Count == 0 ? "entries in both, unchanged" : "entries in both, entries gained"
            : cv.Placements == 0 && cv.Entries.All(entry => gained.Any(other => other.Entry == entry)) ? "a kind is text without the dot, saved in full"
            : "a kind is text without the dot, saved in part";
        return (outcome, fault);

        bool LosesAWrittenWord(Saved saved) => Words([cv.Text]).Any(word => saved.Words.GetValueOrDefault(word.Key) < word.Value);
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
        List<string> sections =
            [.. content.Sections.SelectMany(section => section.Entries.SelectMany(entry => entry.Lines.Prepend(entry.Title ?? "")).Prepend(section.Heading))];
        return new Saved(entries, sections, Words(
        [
            .. entries.SelectMany(entry => new[] { entry.Item1.Title, entry.Item1.Organization, entry.Item1.Period, entry.Item2 }),
            .. content.Sections.SelectMany(section => section.Entries.SelectMany(entry => entry.Lines.Prepend(entry.Title ?? ""))),
            .. content.Skills.Select(skill => skill.Name),
            content.Summary, content.Preamble,
            // Neither is in an entry, and both readings hold the same.
            Contact, "Arbetslivserfarenhet Utbildning Kompetenser",
        ]),
            (result.Content.Experience.Count > 0 && content.Experiences.Count == 0)
            || (result.Content.Education.Count > 0 && content.Educations.Count == 0));
    }

    private const string Contact = "Test Exempelsson test@example.com";

    private static readonly char[] Between = [' ', '\n', ',', '·', '•', '-', '–', ':', '.', '(', ')', '@', '/'];

    private static Dictionary<string, int> Words(IEnumerable<string?> texts) =>
        texts.SelectMany(text => (text ?? "").Split(Between, StringSplitOptions.RemoveEmptyEntries))
            .GroupBy(word => word, StringComparer.Ordinal)
            .ToDictionary(word => word.Key, word => word.Count(), StringComparer.Ordinal);

    private static Block Text(params string[] lines) => new(lines, []);

    private static bool All(string organization) => true;

    private static bool Nothing(string organization) => false;

    private static bool IsSchool(string organization) =>
        SchoolNames[0].Any(name => name.Organization == organization);

    private static readonly bool[] Blank = [true, false];

    private static readonly string[][] MorePeriods = [Periods[0], Periods[4]];

    private static readonly int[] LongCounts = [33, 34, 40];

    private static IEnumerable<Cv> Cvs() => FirstCvs().Concat(MoreCvs()).Concat(LongCvs());

    // The shapes of the third read, each with every shape above it, and fewer periods and texts.
    private static IEnumerable<Cv> MoreCvs() =>
        from section in new[] { (IsEducation: false, Sets: JobNames.Concat(MoreJobNames)), (IsEducation: true, Sets: SchoolNames) }
        from names in section.Sets
        from header in Headers.Concat(MoreHeaders)
        from periods in MorePeriods
        from body in Bodies[..3]
        from above in Above.Concat(MoreAbove)
        from blank in Blank
        where MoreJobNames.Contains(names) || MoreHeaders.Contains(header) || MoreAbove.Contains(above)
        select Build($"{header.Name} | {body.Name} | {above.Name}", section.IsEducation, names, header.Lines, periods, body.Blocks, above, blank);

    // Around the number of jobs a section holds.
    private static IEnumerable<Cv> LongCvs() =>
        from count in LongCounts
        from header in Headers[..6]
        from above in Above[..2]
        from blank in Blank
        select Build(
            $"{header.Name} × {count * 3} | {above.Name}", isEducation: false, [.. Enumerable.Repeat(JobNames[0], count).SelectMany(names => names)],
            header.Lines, [.. Enumerable.Repeat(Periods[0], count).SelectMany(periods => periods)],
            [.. Enumerable.Repeat(Text(), count * 3)], above, blank);

    private static IEnumerable<Cv> FirstCvs() =>
        from section in new[] { (IsEducation: false, Sets: JobNames), (IsEducation: true, Sets: SchoolNames) }
        from names in section.Sets
        from header in Headers
        from periods in Periods
        from body in Bodies
        from above in Above
        from blank in Blank
        select Build($"{header.Name} | {body.Name} | {above.Name}", section.IsEducation, names, header.Lines, periods, body.Blocks, above, blank);

    private static Cv Build(
        string kind, bool isEducation, (string Title, string Organization)[] names, Func<string, string, string, string[]> header,
        string[] periods, Block[] bodies, Over above, bool blank)
    {
        List<string> lines = [.. above.Block.Lines];
        List<Written> entries = [.. above.Block.Entries];
        for (var i = 0; i < names.Length; i++)
        {
            lines.AddRange(header(names[i].Title, names[i].Organization, periods[i]));
            lines.AddRange(bodies[i].Lines);
            if (blank)
                lines.Add("");
            if (!IsPlacement(names[i]))
                entries.Add(new Written(names[i].Title, names[i].Organization, periods[i]));
            if (!above.MakesText(bodies[i].Entries is [] ? "" : bodies[i].Entries[0].Organization))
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

        bool IsPlacement((string Title, string Organization) name) =>
            (isEducation && name.Organization == Company) || (!isEducation && above.MakesText(name.Organization));
    }
}
