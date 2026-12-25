using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2368, ADR 0213. The committed file is well-formed, which <see cref="TheShippedFile_Loads"/> pins. The
/// malformed streams show that a file edited by hand is refused, with the rule and the place in the message.
/// </summary>
public sealed class SkillAdditionsLoaderTests
{
    private const string WellFormed = """
        {"additionsVersion":"1","taxonomyVersion":"30","measuredAt":"2026-12-24","measuredAds":1000,
        "synonyms":[{"conceptId":"aaaa_bbb_ccc","preferredLabel":"MS Kalkyl","reason":"The same program.",
        "surfaces":[{"text":"Kalkyl","capitalOnly":true,"notBefore":["Plus"],"measured":{"ads":100,"read":40,"right":38}},
        {"text":"kalkylprogrammet","capitalOnly":false,"measured":{"ads":10,"read":10,"right":10}}]}],
        "adopted":[{"conceptId":"dddd_eee_fff","preferredLabel":"Ramverk","fromVersion":"32","reason":"New in 32.",
        "surfaces":[{"text":"ramverk","capitalOnly":false,"measured":{"ads":200,"read":41,"right":41}}]}],
        "own":[{"conceptId":"jbl-eget-ord","preferredLabel":".Eget","reason":"In no version.",
        "surfaces":[{"text":".Eget","capitalOnly":false,"measured":{"ads":300,"read":42,"right":42}}]}]}
        """;

    [Fact]
    public void AWellFormedFile_LoadsWhatItLists()
    {
        var additions = Load(WellFormed);

        additions.TaxonomyVersion.ShouldBe("30");
        additions.Synonyms.Select(Describe).ShouldBe(["aaaa_bbb_ccc|MS Kalkyl|Kalkyl,True,Plus|kalkylprogrammet,False,"]);
        additions.Adopted.Select(Describe).ShouldBe(["dddd_eee_fff|Ramverk|ramverk,False,"]);
        additions.Own.Select(Describe).ShouldBe(["jbl-eget-ord|.Eget|.Eget,False,"]);
    }

    [Fact]
    public void TheShippedFile_Loads()
    {
        var additions = SkillAdditionsLoader.Load();

        additions.Synonyms.Concat(additions.Adopted).Concat(additions.Own).ShouldNotBeEmpty();
    }

    [Fact]
    public void EmptyAdoptedAndOwn_AreAccepted()
    {
        using var file = JsonDocument.Parse(WellFormed);
        var synonyms = file.RootElement.GetProperty("synonyms").GetRawText();

        var additions = Load(File(synonyms, "[]", "[]"));

        additions.Synonyms.Count.ShouldBe(1);
        additions.Adopted.ShouldBeEmpty();
        additions.Own.ShouldBeEmpty();
    }

    // Each case replaces one part of the well-formed file.
    [Theory]
    [InlineData("\"additionsVersion\":\"1\"", "\"additionsVersion\":\" \"", "no additionsVersion")]
    [InlineData("\"additionsVersion\":\"1\",", "", "no additionsVersion")]
    [InlineData("\"taxonomyVersion\":\"30\"", "\"taxonomyVersion\":\"\"", "no taxonomyVersion")]
    [InlineData("\"measuredAt\":\"2026-12-24\"", "\"measuredAt\":\"\"", "no measuredAt")]
    [InlineData("\"measuredAds\":1000", "\"measuredAds\":0", "no measuredAds above zero")]
    [InlineData("\"conceptId\":\"aaaa_bbb_ccc\"", "\"conceptId\":\"not an id\"", "an invalid concept id at synonyms entry 0")]
    [InlineData("\"conceptId\":\"aaaa_bbb_ccc\",", "", "an invalid concept id at synonyms entry 0")]
    [InlineData("\"jbl-eget-ord\"", "\"jbl-abcdefghijklmnopqrstuvwxyz-abc\"", "an invalid concept id at own entry 0")]
    [InlineData("\"jbl-eget-ord\"", "\"jbl-Eget\"", "an own concept id outside the own format at own entry 0")]
    [InlineData("\"jbl-eget-ord\"", "\"gggg_hhh_iii\"", "an own concept id outside the own format at own entry 0")]
    [InlineData("\"aaaa_bbb_ccc\"", "\"jbl-kalkyl\"", "an own concept id outside the own list at synonyms entry 0")]
    [InlineData("\"dddd_eee_fff\"", "\"jbl-ramverk\"", "an own concept id outside the own list at adopted entry 0")]
    [InlineData("\"dddd_eee_fff\"", "\"aaaa_bbb_ccc\"", "a repeated concept id at adopted entry 0")]
    [InlineData("\"reason\":\"The same program.\"", "\"reason\":\" \"", "no reason at synonyms entry 0")]
    [InlineData("\"MS Kalkyl\"", "\"\"", "a blank or untrimmed preferredLabel at synonyms entry 0")]
    [InlineData("\"MS Kalkyl\"", "\"MS Kalkyl \"", "a blank or untrimmed preferredLabel at synonyms entry 0")]
    [InlineData("\"fromVersion\":\"32\",", "", "no fromVersion at adopted entry 0")]
    [InlineData("\"reason\":\"In no version.\"", "\"reason\":\"In 32.\",\"fromVersion\":\"32\"", "a fromVersion outside the adopted list at own entry 0")]
    [InlineData("\"Ramverk\"", "\"Ett ramverk\"", "a preferredLabel that is not the first surface at adopted entry 0")]
    [InlineData("\"preferredLabel\":\".Eget\"", "\"preferredLabel\":\"Eget\"", "a preferredLabel that is not the first surface at own entry 0")]
    [InlineData("{\"text\":\".Eget\",\"capitalOnly\":false,\"measured\":{\"ads\":300,\"read\":42,\"right\":42}}", "", "no surfaces at own entry 0")]
    [InlineData("\"text\":\"kalkylprogrammet\"", "\"text\":\" \"", "blank, untrimmed or broken over two lines at synonyms entry 0, surface 1")]
    [InlineData("\"text\":\"kalkylprogrammet\"", "\"text\":\" kalkylprogrammet\"", "blank, untrimmed or broken over two lines at synonyms entry 0, surface 1")]
    [InlineData("\"text\":\"kalkylprogrammet\"", "\"text\":\"kalkyl\\nprogrammet\"", "blank, untrimmed or broken over two lines at synonyms entry 0, surface 1")]
    [InlineData("\"text\":\"kalkylprogrammet\"", "\"text\":\"KALKYL\"", "a repeated surface text at synonyms entry 0, surface 1")]
    [InlineData("\"text\":\"ramverk\"", "\"text\":\"kalkyl\"", "a repeated surface text at adopted entry 0, surface 0")]
    [InlineData("\"capitalOnly\":true,", "", "no capitalOnly at synonyms entry 0, surface 0")]
    [InlineData("\"text\":\"Kalkyl\"", "\"text\":\"kalkyl\"", "does not begin with an upper-case letter at synonyms entry 0, surface 0")]
    [InlineData("\"text\":\"Kalkyl\"", "\"text\":\".Kalkyl\"", "does not begin with an upper-case letter at synonyms entry 0, surface 0")]
    [InlineData("[\"Plus\"]", "[\"\"]", "a notBefore word that is not letters and digits alone at synonyms entry 0, surface 0")]
    [InlineData("[\"Plus\"]", "[\"Plus 2\"]", "a notBefore word that is not letters and digits alone at synonyms entry 0, surface 0")]
    [InlineData(",\"measured\":{\"ads\":200,\"read\":41,\"right\":41}", "", "no measured at adopted entry 0, surface 0")]
    [InlineData("\"ads\":10,\"read\":10,\"right\":10", "\"ads\":9,\"read\":9,\"right\":9", "a surface in too few ads at synonyms entry 0, surface 1")]
    [InlineData("\"read\":40,\"right\":38", "\"read\":39,\"right\":39", "too few hits read at synonyms entry 0, surface 0")]
    [InlineData("\"read\":10,\"right\":10", "\"read\":9,\"right\":9", "too few hits read at synonyms entry 0, surface 1")]
    [InlineData("\"read\":41,\"right\":41", "\"read\":41,\"right\":42", "more hits right than read at adopted entry 0, surface 0")]
    [InlineData("\"read\":40,\"right\":38", "\"read\":40,\"right\":37", "too few hits right at synonyms entry 0, surface 0")]
    public void AMalformedFile_IsRefused(string part, string replacement, string rule) =>
        Should.Throw<InvalidOperationException>(() => Load(With(part, replacement))).Message.ShouldContain(rule);

    [Theory]
    [InlineData("synonyms")]
    [InlineData("adopted")]
    [InlineData("own")]
    public void AMissingList_IsRefused(string list)
    {
        using var file = JsonDocument.Parse(WellFormed);
        var members = file.RootElement.EnumerateObject()
            .Where(member => member.Name != list)
            .Select(member => $"\"{member.Name}\":{member.Value.GetRawText()}");

        Should.Throw<InvalidOperationException>(() => Load($"{{{string.Join(',', members)}}}"))
            .Message.ShouldContain($"no {list} list");
    }

    [Fact]
    public void AFileWithoutEntries_IsRefused() =>
        Should.Throw<InvalidOperationException>(() => Load(File("[]", "[]", "[]"))).Message.ShouldContain("list no entry");

    [Fact]
    public void AnEmptyEntry_IsRefused() =>
        Should.Throw<InvalidOperationException>(() => Load(File("[null]", "[]", "[]")))
            .Message.ShouldContain("an empty entry at synonyms entry 0");

    [Fact]
    public void TheJsonNull_IsRefused() =>
        Should.Throw<InvalidOperationException>(() => Load("null")).Message.ShouldContain("null");

    // A misspelt "capitalOnly" or "notBefore" must not pass as a rule that is not there.
    [Theory]
    [InlineData("\"additionsVersion\":\"1\"", "\"additionsVersion\":\"1\",\"source\":\"x\"", "source")]
    [InlineData("\"reason\":\"New in 32.\"", "\"reason\":\"New in 32.\",\"note\":\"x\"", "note")]
    [InlineData("\"notBefore\"", "\"notbefore\"", "notbefore")]
    [InlineData("\"ads\":200", "\"ads\":200,\"wrong\":1", "wrong")]
    public void AnUnknownMember_IsRefused(string part, string replacement, string member) =>
        Should.Throw<JsonException>(() => Load(With(part, replacement))).Message.ShouldContain(member);

    private static string With(string part, string replacement)
    {
        WellFormed.Split(part).Length.ShouldBe(2, $"The well-formed file must hold {part} once.");
        return WellFormed.Replace(part, replacement, StringComparison.Ordinal);
    }

    private static string File(string synonyms, string adopted, string own) =>
        $$"""
        {"additionsVersion":"1","taxonomyVersion":"30","measuredAt":"2026-12-24","measuredAds":1000,
        "synonyms":{{synonyms}},"adopted":{{adopted}},"own":{{own}}}
        """;

    private static string Describe(SkillAddition addition) =>
        string.Join('|', addition.Surfaces
            .Select(s => $"{s.Text},{s.CapitalOnly},{string.Join('+', s.NotBefore)}")
            .Prepend(addition.PreferredLabel)
            .Prepend(addition.ConceptId));

    private static SkillAdditions Load(string json)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
        return SkillAdditionsLoader.LoadFrom(stream);
    }
}
