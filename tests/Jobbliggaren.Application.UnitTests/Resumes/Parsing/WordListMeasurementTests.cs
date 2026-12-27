using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;
using static Jobbliggaren.Application.UnitTests.Resumes.Parsing.WordListLayouts;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// Runs alone in this test project. It takes every core, and its own time limit is not met beside another measurement that does.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class WordListMeasurement
{
    public const string Name = "WordListMeasurement";
}

/// <summary>
/// #2465, ADR 0192 D19: how many invented sections read better and worse when Word says which lines are list items.
/// Each section is read twice, with that knowledge and without it. Without it a section reads as it did before the rule.
/// A number that moves is a change of the rule, and the ADR's table moves with it.
/// </summary>
[Collection(WordListMeasurement.Name)]
public partial class WordListMeasurementTests
{
    // Every section, for the numbers in the ADR: 1. Here every 23rd of the 845 608. Both answers stand below.
    private const int Every = 23;

    private readonly HeadingDrivenResumeSegmenter _segmenter = CvParsingLexiconFixture.Segmenter();

    [Fact]
    public void Segment_EveryPairOfHeaderForms_ReadsAsCounted()
    {
        string[] everyPair =
        [
            "Jobs: 650500",
            "better: 175270",
            "a right field lost under limit 1: 2930",
            "of them in a CV that is saved: 2570",
            "saved before, held back now: 2272",
            "saved before with an entry that was right, held back now: 252",
            "held back before, saved now: 168",
            "a word in no field: 0",
            "Educations: 195108",
            "better: 28274",
            "a right field lost under limit 1: 704",
            "of them in a CV that is saved: 656",
            "saved before, held back now: 248",
            "saved before with an entry that was right, held back now: 42",
            "held back before, saved now: 24",
            "a word in no field: 0",
        ];
        string[] every23rd =
        [
            "Jobs: 28283",
            "better: 7577",
            "a right field lost under limit 1: 118",
            "of them in a CV that is saved: 101",
            "saved before, held back now: 106",
            "saved before with an entry that was right, held back now: 12",
            "held back before, saved now: 7",
            "a word in no field: 0",
            "Educations: 8483",
            "better: 1250",
            "a right field lost under limit 1: 31",
            "of them in a CV that is saved: 28",
            "saved before, held back now: 13",
            "saved before with an entry that was right, held back now: 3",
            "held back before, saved now: 2",
            "a word in no field: 0",
        ];

        Measure(Pairs().Where((_, i) => i % Every == 0)).ShouldBe(Every == 1 ? everyPair : every23rd);
    }

    [Fact]
    public void Segment_TheLayoutsTheReadsFound_ReadAsCounted() =>
        Measure(Found()).ShouldBe(
        [
            "Jobs: 7660",
            "better: 657",
            "a right field lost under limit 1: 180",
            "of them in a CV that is saved: 180",
            "a right field lost under limit 3: 42",
            "of them in a CV that is saved: 42",
            "a right field lost under limit 4: 108",
            "of them in a CV that is saved: 108",
            "a false entry more under limit 3: 20",
            "a false entry more under limit 4: 72",
            "a false entry more under limit 5: 16",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 7196",
            "better: 700",
            "a right field lost under limit 3: 36",
            "of them in a CV that is saved: 36",
            "a right field lost under limit 4: 78",
            "of them in a CV that is saved: 78",
            "a false entry more under limit 3: 20",
            "a false entry more under limit 4: 52",
            "a false entry more under limit 5: 32",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    [Fact]
    public void Segment_ListsWithLinesThatAreNoItems_ReadAsCounted() =>
        Measure(ListsWithOtherLines()).ShouldBe(
        [
            "Jobs: 8784",
            "better: 48",
            "a right field lost under limit 1: 240",
            "of them in a CV that is saved: 240",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 912",
            "better: 0",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    // The 27 and the 9 are a label or a sentence over a list, which is text under any dated entry.
    [Fact]
    public void Segment_ListsBelowHeadersWithoutAnEmployer_ReadAsCounted() =>
        Measure(HeadersWithoutAnEmployer()).ShouldBe(
        [
            "Jobs: 648",
            "better: 27",
            "saved before, held back now: 9",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 648",
            "better: 0",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    // The 4 are a label or a sentence over a list too. A line above the header is no part of the entry, so it is none of its
    // two names: with it counted as one, 28 were held back.
    [Fact]
    public void Segment_ListsBelowAHeaderWithALineAboveIt_ReadAsCounted() =>
        Measure(HeadersBelowALine()).ShouldBe(
        [
            "Jobs: 672",
            "better: 84",
            "saved before, held back now: 4",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 672",
            "better: 0",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    // The 321 end in a sentence, which made the whole list text before a line that is no item was asked about. 564 were lost
    // when a list with such a line could stand under a header.
    [Fact]
    public void Segment_UndatedHeadersOverAListWithALine_ReadAsCounted() =>
        Measure(HeadersThatEndInAMarkOverALine()).ShouldBe(
        [
            "Jobs: 6048",
            "better: 0",
            "a right field lost under limit 1: 321",
            "of them in a CV that is saved: 321",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 3960",
            "better: 0",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    [Fact]
    public void Segment_ListsBelowAListOfSentences_ReadAsCounted() =>
        Measure(ListsBelowSentences()).ShouldBe(
        [
            "Jobs: 2400",
            "better: 1728",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    // A list over a line that is no item is not taken here. With it, 120 more of the jobs below would read better and 480 of
    // these would lose an undated job.
    [Fact]
    public void Segment_ListsWithOtherLinesBelowAPeriodInAnotherForm_ReadAsCounted() =>
        Measure(ListsWithOtherLinesBelowAPeriodInAnotherForm()).ShouldBe(
        [
            "Jobs: 17568",
            "better: 12",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 1824",
            "better: 0",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    [Fact]
    public void Segment_ListsBelowARoleAloneWithItsPeriodInAnotherForm_ReadAsCounted() =>
        Measure(PeriodsWithoutAnEmployer()).ShouldBe(
        [
            "Jobs: 1026",
            "better: 0",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 936",
            "better: 0",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    // The 2 are a false entry made of two courses, over degrees whose school is not read beside a dot and a period in brackets.
    [Fact]
    public void Segment_ListsBelowDottedHeaders_ReadAsCounted() =>
        Measure(DottedHeaders()).ShouldBe(
        [
            "Jobs: 2400",
            "better: 1120",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 2256",
            "better: 906",
            "saved before, held back now: 2",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

    // The undated entry written as list items directly below is limit 1. The entry above is read right in every one of them,
    // so none is left without an entry that is right. Before its title was read without its period, 88 jobs and 55
    // educations were.
    [Fact]
    public void Segment_ListsBelowAPeriodInAnotherForm_ReadAsCounted()
    {
        Measure(PeriodsInOtherForms()).ShouldBe(
        [
            "Jobs: 1560",
            "better: 700",
            "a right field lost under limit 1: 160",
            "of them in a CV that is saved: 160",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
            "Educations: 1200",
            "better: 300",
            "a right field lost under limit 1: 100",
            "of them in a CV that is saved: 100",
            "saved before, held back now: 0",
            "saved before with an entry that was right, held back now: 0",
            "held back before, saved now: 0",
            "a word in no field: 0",
        ]);

        var lost = PeriodsInOtherForms()
            .Select(layout => (Layout: layout, Before: Read(layout, withTheList: false), After: Read(layout, withTheList: true)))
            .Where(read => Lost(read.Layout, read.Before, read.After).Count > 0)
            .ToLookup(read => read.Layout.IsEducation, read => SavedARightEntry(read.Layout, read.After));
        (lost[false].Count(), lost[false].Count(right => !right), lost[true].Count(), lost[true].Count(right => !right))
            .ShouldBe((160, 0, 100, 0));
    }

    // Lines a hostile file can hold in any number. When the rule looked for a dated line above every group of items the
    // time grew with the square of the length: minutes for the four forms without a date. The first two still form such a
    // group, so they are the ones that fail if that search comes back.
    [Theory]
    [InlineData("", "*a|b, c|")]
    [InlineData("", "Kurs, Skola|*Handel|")]
    [InlineData("*x|", "-a|b;|")]
    [InlineData("", "a b.|*c|")]
    [InlineData("2020 - 2023|", "*a|b, c|")]
    [InlineData("2020 - 2023|Testledare, Exempel AB|", "*a|2017 - 2020|Testare, Prov AB|")]
    public void Segment_ManyGroupsOfItemsInOneSection_TakesLinearTime(string opening, string group)
    {
        var body = opening + string.Concat(Enumerable.Repeat(group, 16_000)).TrimEnd('|');
        var started = Stopwatch.GetTimestamp();

        Read(new Layout(false, body, []), withTheList: true);
        Read(new Layout(true, body, []), withTheList: true);

        Stopwatch.GetElapsedTime(started).ShouldBeLessThan(TimeSpan.FromSeconds(30));
    }

    private sealed record Result(Layout Layout, Reading Before, Reading After, int[] Was, int[] Now, List<int> Lost)
    {
        internal bool ReadsBetter => Now.Zip(Was).All(pair => pair.First >= pair.Second) && !Now.SequenceEqual(Was);

        internal bool IsHeldBack => IsSaved(Before) && !IsSaved(After);

        internal bool AddsAFalseEntry =>
            FalseEntries(Layout, After) > FalseEntries(Layout, Before)
            || After.Entries.Length > Math.Max(Before.Entries.Length, Layout.Entries.Length);

        // As many times as it was written: the same word can stand in both entries.
        internal bool LosesAWord
        {
            get
            {
                var written = Count(Layout.Body);
                var before = Count(TextOf(Before));
                var after = Count(TextOf(After));
                return before.Any(word => !Joins.Contains(word.Key)
                    && after.GetValueOrDefault(word.Key) < Math.Min(word.Value, written.GetValueOrDefault(word.Key)));
            }
        }
    }

    private List<string> Measure(IEnumerable<Layout> layouts)
    {
        var results = layouts.AsParallel().AsOrdered().Select(layout =>
        {
            var before = Read(layout, withTheList: false);
            var after = Read(layout, withTheList: true);
            return new Result(layout, before, after, Score(layout, before), Score(layout, after), Lost(layout, before, after));
        }).ToList();

        var report = new List<string>();
        foreach (var section in results.GroupBy(result => result.Layout.IsEducation))
        {
            Add(section.Key ? "Educations" : "Jobs", section.Count());
            Add("better", section.Count(result => result.ReadsBetter));
            foreach (var limit in section
                .SelectMany(result => result.Lost.Distinct().Select(limit => (Limit: limit, IsSaved: IsSaved(result.After))))
                .GroupBy(lost => lost.Limit).OrderBy(group => group.Key))
            {
                Add($"a right field lost under {Name(limit.Key)}", limit.Count());
                Add("of them in a CV that is saved", limit.Count(lost => lost.IsSaved));
            }

            foreach (var limit in section.Where(result => result.AddsAFalseEntry).GroupBy(result => LimitOf(result.Layout)).OrderBy(group => group.Key))
                Add($"a false entry more under {Name(limit.Key)}", limit.Count());

            Add("saved before, held back now", section.Count(result => result.IsHeldBack));
            Add("saved before with an entry that was right, held back now", section.Count(result => result.IsHeldBack && SavedARightEntry(result.Layout, result.Before)));
            Add("held back before, saved now", section.Count(result => !IsSaved(result.Before) && IsSaved(result.After)));
            Add("a word in no field", section.Count(result => result.LosesAWord));
        }

        // What no limit names, to read.
        foreach (var result in results.Where(result => result.Lost.Contains(0) || result.LosesAWord || (result.AddsAFalseEntry && LimitOf(result.Layout) == 0)).Take(10))
            report.Add($"{result.Layout.Body} BEFORE {Show(result.Before)} NOW {Show(result.After)}");

        return report;

        static string Name(int limit) => limit == 0 ? "no limit" : $"limit {limit}";

        void Add(string what, int count) => report.Add(string.Create(CultureInfo.InvariantCulture, $"{what}: {count}"));
    }

    // The words a header is split on. They are in no field of any entry.
    private static readonly string[] Joins = ["hos", "på"];

    private sealed record Read1(string? Role, string? Employer, string? Period, string? Text);

    private sealed record Reading(Read1[] Entries, string[] Kept);

    private Reading Read(Layout layout, bool withTheList)
    {
        string[] lines = ["Testa Testsson", layout.IsEducation ? "Utbildning" : "Arbetslivserfarenhet", .. layout.Body.Split('|')];
        var text = string.Join('\n', lines.Select(line => line.TrimStart('*')));
        var content = (withTheList
            ? _segmenter.Segment(text, CvTextProvenance.For(text, [.. lines.Select(line => new CvLineProvenance(null, null, null, line.StartsWith('*')))]))
            : _segmenter.Segment(text)).Content;
        return new Reading(
            layout.IsEducation
                ? [.. content.Education.Select(e => new Read1(e.Degree, e.Institution, e.Period, e.Description))]
                : [.. content.Experience.Select(e => new Read1(e.Title, e.Organization, e.Period, e.Description))],
            [.. content.Sections.SelectMany(section => section.Entries).SelectMany(entry => entry.Lines)]);
    }

    // The entry read for each entry written: the one with its role, else the one with its employer.
    private static Read1?[] Match(Layout layout, Reading reading) =>
        [.. layout.Entries.Select(written =>
            reading.Entries.FirstOrDefault(read => read.Role == written.Role)
            ?? reading.Entries.FirstOrDefault(read => IsEmployer(read.Employer, written)))];

    // Exempel AB for "Exempel AB, Göteborg" is right too.
    private static bool IsEmployer(string? read, Entry written) =>
        read is not null && (read == written.Employer
            || ((read.StartsWith(written.Employer + ", ", StringComparison.Ordinal) || read.StartsWith(written.Employer + " - ", StringComparison.Ordinal))
                && !read.Contains(written.Role, StringComparison.Ordinal)));

    // Role, employer, period and text of one entry written.
    private static bool[] Fields(Entry written, Read1? read)
    {
        if (read is null)
            return [false, false, false, false];

        var text = Lines(read.Text);
        var at = 0;
        foreach (var line in text)
        {
            if (at < written.Text.Length && line == written.Text[at])
                at++;
        }

        return
        [
            read.Role == written.Role, IsEmployer(read.Employer, written), written.Period is not null && read.Period == written.Period,
            at == written.Text.Length && text.All(written.Lines.Contains),
        ];
    }

    // The limits of the entries that had a right field before and have not now. The items of an entry under a limit are
    // text in the entry above it, so a text that is no longer right alone stands under the same limit.
    private static List<int> Lost(Layout layout, Reading before, Reading after)
    {
        var was = Match(layout, before);
        var now = Match(layout, after);
        var limits = new List<int>();
        for (var i = 0; i < layout.Entries.Length; i++)
        {
            var written = layout.Entries[i];
            var had = Fields(written, was[i]);
            var has = Fields(written, now[i]);
            if (Enumerable.Range(0, 3).Any(field => had[field] && !has[field]))
                limits.Add(written.Limit);
            else if (had[3] && !has[3])
                limits.Add(LimitOf(layout));
        }

        return limits;
    }

    private static int LimitOf(Layout layout) => layout.Entries.Max(entry => entry.Limit);

    // Each a number that should be high: right fields, wrong fields, false entries, lines in another entry, lines in the right one.
    private static int[] Score(Layout layout, Reading reading)
    {
        var matched = Match(layout, reading);
        int[] right = [0, 0, 0, 0];
        var wrong = 0;
        var strayed = 0;
        var home = 0;
        for (var i = 0; i < layout.Entries.Length; i++)
        {
            var written = layout.Entries[i];
            var read = matched[i];
            foreach (var other in reading.Entries.Where(entry => !ReferenceEquals(entry, read)))
            {
                string[] lines = [.. Lines(other.Role), .. Lines(other.Employer), .. Lines(other.Text)];
                strayed += written.Lines.Count(line =>
                    lines.Contains(line) && line.Length > 3 && !char.IsDigit(line[0]) && layout.Entries.Count(entry => entry.Lines.Contains(line)) == 1);
            }

            if (read is null)
                continue;

            var fields = Fields(written, read);
            for (var field = 0; field < fields.Length; field++)
                right[field] += fields[field] ? 1 : 0;

            wrong += (read.Role is not null && !fields[0] ? 1 : 0) + (read.Employer is not null && !fields[1] ? 1 : 0)
                + (read.Period is not null && !fields[2] ? 1 : 0);
            home += Lines(read.Text).Count(written.Text.Contains);
        }

        return [.. right, -wrong, -Math.Max(0, reading.Entries.Length - layout.Entries.Length), -strayed, home];
    }

    // An automatic save asks for one entry with a role and an employer.
    private static bool IsSaved(Reading reading) => reading.Entries.Any(entry => entry.Role is not null && entry.Employer is not null);

    private static bool SavedARightEntry(Layout layout, Reading reading) =>
        reading.Entries.Any(entry => layout.Entries.Any(written => entry.Role == written.Role && IsEmployer(entry.Employer, written)));

    // An entry with neither the role nor the employer of an entry that was written.
    private static int FalseEntries(Layout layout, Reading reading) =>
        reading.Entries.Count(read => !layout.Entries.Any(written => read.Role == written.Role || IsEmployer(read.Employer, written)));

    private static string TextOf(Reading reading) =>
        string.Join('\n', reading.Entries.SelectMany(entry => new[] { entry.Role, entry.Employer, entry.Period, entry.Text }).Concat(reading.Kept));

    private static Dictionary<string, int> Count(string text) =>
        Word().Matches(text).CountBy(word => word.Value).ToDictionary();

    private static string[] Lines(string? text) => text?.Split('\n', StringSplitOptions.RemoveEmptyEntries) ?? [];

    private static string Show(Reading reading) =>
        string.Join(" ", reading.Entries.Select(entry =>
            $"[{entry.Role ?? "-"} | {entry.Employer ?? "-"} | {entry.Period ?? "-"} | {entry.Text?.Replace("\n", " / ", StringComparison.Ordinal) ?? "-"}]"))
        + (reading.Kept.Length > 0 ? $" {{{string.Join(" / ", reading.Kept)}}}" : "");

    [GeneratedRegex(@"[\p{L}\p{Nd}]+")]
    private static partial Regex Word();
}
