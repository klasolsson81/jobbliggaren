using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Jobbliggaren.Application.JobAds.Requirements;
using Jobbliggaren.Infrastructure.JobAds.Requirements;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Requirements;

/// <summary>
/// #2484 (ADR 0213) — the rule file's shape checks, driven through the real <c>LoadFrom(Stream)</c> seam with one
/// defect at a time put into the shipped file. Every defect must fail loud at host build, because a malformed rule set
/// is a public page that silently quotes nothing or the wrong lines.
/// </summary>
public class JobAdRequirementRuleSetLoaderTests
{
    private static JsonObject ShippedFile()
    {
        using var stream = typeof(JobAdRequirementRuleSetLoader).Assembly
            .GetManifestResourceStream(JobAdRequirementRuleSetLoader.ResourceName)!;
        return JsonNode.Parse(stream)!.AsObject();
    }

    private static JobAdRequirementRuleSet Load(JsonObject file) =>
        JobAdRequirementRuleSetLoader.LoadFrom(new MemoryStream(Encoding.UTF8.GetBytes(file.ToJsonString())));

    [Fact]
    public void Load_LoadsTheShippedFile_WithItsVersionAndThePublicContractsBounds()
    {
        var rules = JobAdRequirementRuleSetLoader.Load();

        rules.Version.ShouldBe("1.0.0");
        // The three the wire contract states (ADR 0213). A change here is a change to what the page promises.
        rules.MinQuoteLength.ShouldBe(8);
        rules.MaxQuoteLength.ShouldBe(320);
        rules.MaxQuotesPerKind.ShouldBe(10);
    }

    [Fact]
    public void Load_CompilesEveryPattern_ForLinearTimeMatchingWithATimeout()
    {
        var rules = JobAdRequirementRuleSetLoader.Load();
        Regex[] patterns =
        [
            .. rules.Required.Cues, .. rules.Required.Negations, .. rules.Required.Headings,
            .. rules.Merit.Cues, .. rules.Merit.Negations, .. rules.Merit.Headings,
            .. rules.SectionHeadings, rules.SectionPrefix, rules.KeyValueLine, rules.ContactLine, rules.RunningTextLine, rules.OpenTail, rules.BlockEnd,
            rules.ClosedLine, rules.Bullet, rules.SentenceBoundary,
        ];

        patterns.ShouldAllBe(p => p.Options.HasFlag(RegexOptions.NonBacktracking | RegexOptions.CultureInvariant));
        patterns.ShouldAllBe(p => p.MatchTimeout == JobAdRequirementRuleSetLoader.MatchTimeout);
        patterns.Where(p => !p.Options.HasFlag(RegexOptions.IgnoreCase))
            .ShouldBe([rules.KeyValueLine, rules.Bullet, rules.SentenceBoundary], "a capital letter carries the meaning in these alone");
    }

    [Fact]
    public void LoadFrom_TheShippedFileUnchanged_Loads() =>
        Load(ShippedFile()).Required.Cues.ShouldNotBeEmpty("the control case for the defects below");

    [Theory]
    [InlineData("ruleSetVersion", "\"\"")]
    [InlineData("ruleSetVersion", "\"v1\"")]
    [InlineData("minQuoteLength", "0")]
    [InlineData("maxQuoteLength", "7")] // below the least length
    [InlineData("maxQuotesPerKind", "0")]
    [InlineData("maxBlockItems", "0")]
    [InlineData("minSpacedItems", "0")]
    [InlineData("maxHeadingLength", "0")]
    [InlineData("maxSectionLength", "0")]
    [InlineData("proseLength", "0")]
    [InlineData("minCapitalLetters", "0")]
    [InlineData("maxDescriptionLength", "0")]
    [InlineData("sectionHeadings", "[]")]
    [InlineData("sectionHeadings", "null")]
    [InlineData("sectionHeadings", "[\"\"]")]
    [InlineData("sectionPrefix", "\"(om\"")] // does not compile
    [InlineData("keyValueLine", "\"(?<!x)a\"")] // a lookbehind: not linear-time
    [InlineData("contactLine", "\"\"")]
    [InlineData("runningTextLine", "\"\"")]
    [InlineData("openTail", "\"a(?=b)\"")] // a lookahead
    [InlineData("blockEnd", "\"(a)\\\\1\"")] // a backreference
    [InlineData("closedLine", "\"\"")]
    [InlineData("bullet", "\" \"")]
    [InlineData("sentenceBoundary", "\"[.!?]+\"")] // no end group
    [InlineData("lineOpeners", "\"\"")]
    [InlineData("headingTrimStart", "\"\"")]
    [InlineData("headingTrimEnd", "\"\"")]
    [InlineData("tokenTrimStart", "\"\"")]
    [InlineData("abbreviations", "[]")]
    [InlineData("abbreviations", "[null]")]
    [InlineData("abbreviations", "[\"t.ex\"]")] // no full stop
    [InlineData("abbreviations", "[\"T.ex.\"]")] // not lower case
    [InlineData("abbreviations", "[\"eller motsv.\"]")] // two words
    [InlineData("abbreviations", "[\"t.ex.\", \"t.ex.\"]")]
    [InlineData("note", "\"x\"")] // a key the loader does not map
    public void LoadFrom_FailsLoud_OnATopLevelDefect(string key, string value)
    {
        var file = ShippedFile();
        file[key] = JsonNode.Parse(value);

        Should.Throw<InvalidOperationException>(() => Load(file));
    }

    [Theory]
    [InlineData("cues", "[]")]
    [InlineData("cues", "[\"krav(?!ställ)\"]")]
    [InlineData("negations", "[]")]
    [InlineData("headings", "[]")]
    [InlineData("headings", "null")]
    [InlineData("note", "\"x\"")]
    public void LoadFrom_FailsLoud_OnADefectInEitherKind(string key, string value)
    {
        foreach (var kind in new[] { "required", "merit" })
        {
            var file = ShippedFile();
            file[kind]![key] = JsonNode.Parse(value);

            Should.Throw<InvalidOperationException>(() => Load(file), kind);
        }
    }

    [Fact]
    public void LoadFrom_FailsLoud_WhenAnyKeyIsMissing()
    {
        foreach (var key in ShippedFile().Select(member => member.Key).Where(key => key != "//"))
        {
            var file = ShippedFile();
            file.Remove(key).ShouldBeTrue();

            Should.Throw<InvalidOperationException>(() => Load(file), key);
        }
    }

    [Fact]
    public void LoadFrom_FailsLoud_OnSomethingThatIsNotJson() =>
        Should.Throw<InvalidOperationException>(
            () => JobAdRequirementRuleSetLoader.LoadFrom(new MemoryStream(Encoding.UTF8.GetBytes("Krav:"))));
}
