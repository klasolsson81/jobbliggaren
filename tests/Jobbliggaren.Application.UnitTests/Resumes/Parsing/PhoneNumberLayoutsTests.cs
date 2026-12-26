using System.Text.RegularExpressions;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2556: the phone number of every layout, beside the one that was read before: the first run of digits written like a
/// number, over line breaks too. The counts are exact, so a change that moves one of them is seen.
///
/// <para>Each line says why the old value was refused, what it was and what is read now. Two kinds must never appear:
/// "NO REASON", a value that changed though nothing in it was refused, and "-> the referee's", another person's number
/// that was not read before. "The user's own -> none" is a number broken over two lines with more text right after it on
/// the second one.</para>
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
        counts.ShouldBe(
        [
            "8 × a line break: no number -> no number",
            "41 × a line break: no number -> none",
            "320 × a line break: no number -> none, and the CV has none",
            "491 × a line break: no number -> the user's own",
            "1431 × a line break: the referee's -> the user's own",
            "176 × a line break: the user's own -> none",
            "984 × a line break: the user's own -> the user's own",
            "1 × a line break: the user's own and more -> none",
            "1594 × a line break: the user's own and more -> the user's own",
            "155 × a personnummer: no number -> none",
            "1409 × a personnummer: no number -> none, and the CV has none",
            "970 × a personnummer: no number -> the user's own",
            "16 × a personnummer: the referee's -> the user's own",
            "16 × a personnummer: the user's own and more -> none",
            "1548 × a personnummer: the user's own, like a personnummer -> none",
            "970 × a personnummer: the user's own, like a personnummer -> the user's own",
            "499 × an address: no number -> none",
            "5095 × an address: no number -> none, and the CV has none",
            "3961 × an address: no number -> the user's own",
            "16 × an address: the referee's -> the user's own",
            "4951 × as before, on one line: the user's own",
            "32 × as before: no number",
            "23080 × as before: the referee's",
            "18022 × as before: the user's own",
            "120 × as before: the user's own and more",
            "10 × dates: no number -> no number",
            "2008 × dates: no number -> none",
            "13310 × dates: no number -> none, and the CV has none",
            "18596 × dates: no number -> the user's own",
            "30 × dates: no number -> the user's own and more",
            "90 × dates: the referee's -> the user's own",
            "24 × dates: the user's own and more -> the user's own",
            "795 × several of them: no number -> none",
            "5548 × several of them: no number -> none, and the CV has none",
            "15730 × several of them: no number -> the user's own",
            "2630 × several of them: the referee's -> the user's own",
            "1168 × several of them: the user's own -> the user's own",
            "183 × several of them: the user's own and more -> none",
            "330 × several of them: the user's own and more -> the user's own",
            "168 × several of them: the user's own, like a personnummer -> none",
            "536 × several of them: the user's own, like a personnummer -> the user's own",
        ], examples);
    }

    private static string Outcome(PhoneNumberLayouts.Layout cv, string? after)
    {
        var (reasons, before) = Before(cv.Text);
        var (was, now) = (Kind(cv, before), Kind(cv, after));
        if (before == after)
            return $"as before: {now}";

        // A number that was broken over two lines had its line break in it.
        if (before is not null && after == OneSpace().Replace(before, " "))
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
        _ when cv.OwnNumbers.Contains(OneSpace().Replace(phone, " ")) => "the user's own",
        _ when cv.OwnNumbers.Any(own => phone.Contains(own, StringComparison.Ordinal)) => "the user's own and more",
        _ => "no number",
    };

    [GeneratedRegex(@"\s+")]
    private static partial Regex OneSpace();
}
