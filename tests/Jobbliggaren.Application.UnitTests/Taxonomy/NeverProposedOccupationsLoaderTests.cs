using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.JobAds.Abstractions;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365 — declared unreachable: the committed list is well-formed, which
/// <see cref="OccupationsThatTellAnAffiliationTests"/> pins through the real load. The streams below assert how
/// the loader degrades if that broke: a malformed list stops the load and never becomes an empty one, and the
/// error names no occupation.
/// </summary>
public sealed class NeverProposedOccupationsLoaderTests
{
    private const string Reasons = """{"faith":"en mening"}""";

    private const string Group = """{"conceptId":"aaa_1","label":"hemlig grupp","reason":"faith"}""";

    private const string Name = """{"conceptId":"bbb_2","label":"hemligt namn","reason":"faith"}""";

    private const string Word = """{"word":"hemligt ord","reason":"faith"}""";

    [Fact]
    public void LoadFrom_AWellFormedList_LoadsItsGroupsNamesAndWords()
    {
        var loaded = OccupationsThatTellAnAffiliation.LoadFrom(Stream(List()));

        loaded.GroupConceptIds.ShouldBe(["aaa_1"]);
        loaded.Titles.ShouldBe(["hemligt namn", "hemligt ord"], ignoreOrder: true);
        loaded.Titles.Contains("HEMLIGT NAMN").ShouldBeTrue();
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"listVersion":"1",/* a comment */"taxonomyVersion":"30"}""")]
    public void LoadFrom_WhatIsNotStrictJson_Throws(string json) =>
        Should.Throw<JsonException>(() => OccupationsThatTellAnAffiliation.LoadFrom(Stream(json)));

    public static TheoryData<string, string> Malformed => new()
    {
        { "null", "null" },
        { "{}", "listVersion" },
        { """{"listVersion":"1"}""", "taxonomyVersion" },
        { """{"listVersion":"1","taxonomyVersion":"30"}""", "no reasons" },
        { List(reasons: """{"faith":" "}"""), "without a meaning" },
        { List(groups: "[]"), "no groups" },
        { List(names: "[]"), "no names" },
        { List(words: "[]"), "no words" },
        { List(names: "[null]"), "invalid entry 0 in names" },
        { List(names: """[{"conceptId":"bbb_2","reason":"faith"}]"""), "invalid entry 0 in names" },
        { List(names: """[{"label":"hemligt namn ","reason":"faith"}]"""), "invalid entry 0 in names" },
        { List(names: """[{"label":"hemligt namn"}]"""), "no known reason at entry 0 in names" },
        { List(names: """[{"label":"hemligt namn","reason":"annat"}]"""), "no known reason at entry 0 in names" },
        { List(names: $"[{Name},{Name}]"), "repeat entry 1 in names" },
        { List(groups: """[{"label":"hemlig grupp","reason":"faith"}]"""), "invalid entry 0 in groups" },
        { List(words: """[{"label":"hemligt ord","reason":"faith"}]"""), "invalid entry 0 in words" },
    };

    [Theory]
    [MemberData(nameof(Malformed))]
    public void LoadFrom_AMalformedList_ThrowsNamingTheRuleAndNoOccupation(string json, string named)
    {
        var message = Should.Throw<InvalidOperationException>(() => OccupationsThatTellAnAffiliation.LoadFrom(Stream(json)))
            .Message;

        message.ShouldContain(named);
        message.ShouldNotContain("hemlig");
    }

    private static string List(string? reasons = null, string? groups = null, string? names = null, string? words = null) =>
        $$"""{"listVersion":"1","taxonomyVersion":"30","reasons":{{reasons ?? Reasons}},"groups":{{groups ?? $"[{Group}]"}},"names":{{names ?? $"[{Name}]"}},"words":{{words ?? $"[{Word}]"}}}""";

    private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));
}
