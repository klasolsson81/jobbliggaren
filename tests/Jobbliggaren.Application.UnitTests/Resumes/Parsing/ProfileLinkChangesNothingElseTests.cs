using System.Text.RegularExpressions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Parsing;

/// <summary>
/// #2356 (ADR 0215): reading a link changes nothing else. Every layout is parsed with the reader and
/// without it, and no word may be lost and no field may change.
/// </summary>
public partial class ProfileLinkChangesNothingElseTests
{
    private readonly HeadingDrivenResumeSegmenter _with = CvParsingLexiconFixture.Segmenter();

    private readonly HeadingDrivenResumeSegmenter _without =
        new(CvParsingLexiconFixture.Load(), CvPlaceLexiconLoader.Load()) { ReadsProfileLinks = false };

    [Fact]
    public void InEveryLayout_NoWordIsLost_NoFieldChanges_AndOnlyALinkIsReadAsOne()
    {
        var results = ProfileLinkLayouts.All().AsParallel().Select(cv =>
        {
            var after = _with.Segment(cv).Content;
            return (Fault: Fault(_without.Segment(cv).Content, after), Links: after.Contact.Links.Count, Cv: cv);
        }).ToList();
        var faults = results.Where(result => result.Fault is not null).ToList();

        // The number of each kind, with three examples of it.
        faults.GroupBy(result => result.Fault)
            .Select(kind => $"{kind.Count()} × {kind.Key}: {string.Join(" ¦ ", kind.Take(3).Select(result => result.Cv.ReplaceLineEndings("⏎")))}")
            .ShouldBeEmpty();

        // Exact, so a layout that stops being read shows.
        results.Count.ShouldBe(299_250);
        results.Count(result => result.Links > 0).ShouldBe(86_757);
        results.Sum(result => result.Links).ShouldBe(133_457);
    }

    private static string? Fault(ParsedResumeContent before, ParsedResumeContent after)
    {
        var links = after.Contact.Links;
        if (!links.All(IsOneOfTheLinks))
            return "no link";

        if (after.Contact.FullName != before.Contact.FullName || after.Contact.Email != before.Contact.Email
            || after.Contact.Phone != before.Contact.Phone || after.Contact.Location != before.Contact.Location)
        {
            return "name, e-mail, phone or place";
        }

        var words = Words([after.Preamble, .. links]);
        foreach (var (word, count) in Words([before.Preamble]))
        {
            if (words.GetValueOrDefault(word) < count)
                return "a word is lost";
        }

        return after.Experience.Count == before.Experience.Count ? null : "jobs";
    }

    // What stands right after an address and a slash is a page of it, as far as anyone can tell:
    // "www.example.se/Undersköterska". Another address is not.
    private static bool IsOneOfTheLinks(string link) =>
        ProfileLinkLayouts.Links.Contains(link)
        || (ProfileLinkLayouts.Links.Any(known => link.StartsWith(known.TrimEnd('/') + "/", StringComparison.Ordinal))
            && ProfileLinkLayouts.Links.Count(link.Contains) == 1);

    private static Dictionary<string, int> Words(IEnumerable<string?> fields) =>
        fields.SelectMany(field => Word().Matches(field ?? string.Empty).Select(match => match.Value))
            .GroupBy(word => word).ToDictionary(group => group.Key, group => group.Count());

    [GeneratedRegex(@"[\p{L}\p{Nd}]+")]
    private static partial Regex Word();
}
