using System.Text.RegularExpressions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: the phone number of every layout, beside the one that was read before: the first run of digits written like a
/// number, over line breaks too. The counts are exact, so a change that moves one of them is seen.
///
/// <para>Each line says why the old value was refused, what it was and what is read now. A line break in the old value
/// counts as a space. "No number" is a value that holds none of the CV's numbers whole. "The user's own -> none" is a
/// number that passes as a personnummer, or one broken over two lines where nothing says that the halves belong
/// together.</para>
/// </summary>
public partial class PhoneNumberLayoutsTests
{
    private readonly HeadingDrivenResumeSegmenter _sut = CvParsingLexiconFixture.Segmenter();

    [Fact]
    public void InEveryLayout_ANewValue_HasAReason_AndIsNeverAnotherPersons()
    {
        var results = PhoneNumberLayouts.All().AsParallel()
            .Select(cv => (Cv: cv, Outcome: Outcome(cv, _sut.Segment(cv.Text).Content.Contact.Phone))).ToList();

        var counts = results.GroupBy(result => result.Outcome).OrderBy(kind => kind.Key, StringComparer.Ordinal)
            .Select(kind => $"{kind.Count()} × {kind.Key}").ToList();
        var examples = string.Join("\n\n", results.GroupBy(result => result.Outcome)
            .Select(kind => $"{kind.Key}: {kind.First().Cv.Text.ReplaceLineEndings("⏎")}"));

        // A value that is new is always one of the user's own numbers, and it is new only where the old one was refused.
        counts.ShouldAllBe(line => line.Contains("as before") || line.EndsWith("-> the user's own", StringComparison.Ordinal)
            || line.EndsWith("-> the user's own, like a personnummer", StringComparison.Ordinal) || line.Contains("-> none"), examples);
        counts.ShouldAllBe(line => !line.Contains("NO REASON"), examples);
        counts.ShouldBe(
        [
            "90 × a line break: no number -> none",
            "255 × a line break: no number -> none, and the CV has none",
            "23 × a line break: no number -> the user's own",
            "768 × a line break: none -> the user's own",
            "780 × a line break: the referee's -> the user's own",
            "8362 × a line break: the user's own -> none",
            "1898 × a line break: the user's own -> the user's own",
            "2504 × a line break: the user's own and more -> none",
            "1348 × a line break: the user's own and more -> the user's own",
            "1188 × a personnummer: no number -> none",
            "1519 × a personnummer: no number -> none, and the CV has none",
            "679 × a personnummer: no number -> the user's own",
            "36 × a personnummer: the user's own and more -> none",
            "2601 × a personnummer: the user's own, like a personnummer -> none",
            "752 × a personnummer: the user's own, like a personnummer -> the user's own",
            "5862 × an address: no number -> none",
            "5236 × an address: no number -> none, and the CV has none",
            "1347 × an address: no number -> the user's own",
            "31544 × as before, on one line: the user's own",
            "4409 × as before: no number",
            "3036 × as before: none",
            "832 × as before: none, and the CV has none",
            "22601 × as before: the referee's",
            "35974 × as before: the user's own",
            "300 × as before: the user's own and more",
            "29884 × dates: no number -> none",
            "15149 × dates: no number -> none, and the CV has none",
            "11630 × dates: no number -> the user's own",
            "54 × dates: the user's own and more -> none",
            "27147 × several of them: no number -> none",
            "6509 × several of them: no number -> none, and the CV has none",
            "15125 × several of them: no number -> the user's own",
            "708 × several of them: none -> the user's own",
            "699 × several of them: the referee's -> the user's own",
            "327 × several of them: the user's own -> none",
            "1128 × several of them: the user's own -> the user's own",
            "691 × several of them: the user's own and more -> none",
            "290 × several of them: the user's own and more -> the user's own",
            "841 × several of them: the user's own, like a personnummer -> none",
            "518 × several of them: the user's own, like a personnummer -> the user's own",
        ], examples);
    }

    // The link stands above every item, a period among them. In the layouts where it is not read the line below may be the
    // rest of the address (ADR 0215), and the counts are the same as before #2556.
    [Fact]
    public void InTheLayoutsWithALink_AsManyAreReadAsBefore()
    {
        var cvs = PhoneNumberLayouts.All().Where(cv => cv.Text.Contains(PhoneNumberLayouts.Link, StringComparison.Ordinal)).ToList();

        cvs.Count(cv => !_sut.Segment(cv.Text).Content.Contact.Links.Contains(PhoneNumberLayouts.Link)).ShouldBe(6319);
        cvs.Count.ShouldBe(18_711);
    }

    // Without a known heading the unsorted text is the whole CV, and the first 2 000 characters of it are kept, with the
    // first job. The line above a period ended the contact lines before, which took it away.
    [Fact]
    public void InEveryLongLayout_TheUnsortedTextIsTheBeginningOfTheCv()
    {
        var kept = PhoneNumberLayouts.All().Where(cv => cv.Text.EndsWith("körkort.", StringComparison.Ordinal))
            .Select(cv => _sut.Segment(cv.Text).Content.Preamble!).ToList();

        kept.Count.ShouldBe(1406);
        kept.ShouldAllBe(text => text.Contains($"Testare, {PhoneNumberLayouts.FirstEmployer}\n") && !text.Contains("körkort"));
    }

    private static string Outcome(PhoneNumberLayouts.Layout cv, string? after)
    {
        var (reasons, before) = Before(cv.Text);
        var (was, now) = (Kind(cv, before), Kind(cv, after));
        if (before == after)
            return $"as before: {now}";

        // A number that was broken over two lines had its line break in it.
        if (before is not null && after == OnOneLine(before))
            return $"as before, on one line: {now}";

        return $"{(reasons.Count switch { 0 => "NO REASON", 1 => reasons.Single(), _ => "several of them" })}: {was} -> {now}";
    }

    // What was read before, and what is wrong with the runs of digits up to and including it.
    private static (HashSet<string> Reasons, string? Phone) Before(string text)
    {
        var reasons = new HashSet<string>();
        foreach (Match run in ContactPatterns.PhoneOverLines().Matches(text))
        {
            if (run.Value.Contains('\n', StringComparison.Ordinal))
                reasons.Add("a line break");

            AddIfItTouches(PhoneNumberLayouts.Dates, "dates");
            AddIfItTouches(PhoneNumberLayouts.Addresses, "an address");
            AddIfItTouches(PhoneNumberLayouts.Personnummer, "a personnummer");
            if (ContactPatterns.IsPhoneShaped(run.Value))
                return (reasons, run.Value.Trim());

            void AddIfItTouches(string[] values, string reason)
            {
                foreach (var value in values)
                {
                    for (var at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + 1, StringComparison.Ordinal))
                    {
                        if (at < run.Index + run.Length && run.Index < at + value.Length)
                            reasons.Add(reason);
                    }
                }
            }
        }

        return (reasons, null);
    }

    private static string Kind(PhoneNumberLayouts.Layout cv, string? phone) => phone switch
    {
        null => cv.OwnNumbers.Length == 0 ? "none, and the CV has none" : "none",
        PhoneNumberLayouts.RefereesNumber => "the referee's",
        PhoneNumberLayouts.NumberLikeAPersonnummer when cv.OwnNumbers.Contains(phone) => "the user's own, like a personnummer",
        _ when cv.OwnNumbers.Contains(OnOneLine(phone)) => "the user's own",
        _ when cv.OwnNumbers.Any(own => OnOneLine(phone).Contains(own, StringComparison.Ordinal)) => "the user's own and more",
        _ => "no number",
    };

    // "070-" above "000 00 00" is "070-000 00 00".
    private static string OnOneLine(string phone) => OneSpace().Replace(BreakAfterAHyphen().Replace(phone, string.Empty), " ");

    [GeneratedRegex(@"\s+")]
    private static partial Regex OneSpace();

    [GeneratedRegex(@"(?<=-)\s*\n\s*")]
    private static partial Regex BreakAfterAHyphen();
}
