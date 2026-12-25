using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365 — declared unreachable: the committed artefact is well-formed, which
/// <see cref="OccupationWordsArtefactTests"/> pins through the real <c>Load()</c>. The malformed streams
/// below assert how the loader degrades if that broke: a malformed artefact stops the load.
/// </summary>
public sealed class OccupationWordsLoaderTests
{
    [Fact]
    public void LoadFrom_AWellFormedStream_LoadsTheWordsItLists()
    {
        var words = OccupationWordsLoader.LoadFrom(Stream(Artefact(
            """{"word":"Exempelyrke","conceptIds":["aaaa_bbb_ccc","dddd_eee_fff"]},{"word":"Annat yrke","conceptIds":["aaaa_bbb_ccc"],"refused":"other-trade"}""")));

        words.All.Select(w => (w.Word, string.Join(',', w.OccupationNameIds), w.Refused)).ShouldBe(
            [("Exempelyrke", "aaaa_bbb_ccc,dddd_eee_fff", false), ("Annat yrke", "aaaa_bbb_ccc", true)]);
    }

    [Fact]
    public void LoadFrom_TheJsonNull_Throws() =>
        Should.Throw<InvalidOperationException>(() => OccupationWordsLoader.LoadFrom(Stream("null")))
            .Message.ShouldContain("null");

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"wordsVersion":"1",/* a comment */"taxonomyVersion":"30","words":[{"word":"Exempelyrke","conceptIds":["aaaa_bbb_ccc"]}]}""")]
    public void LoadFrom_WhatIsNotStrictJson_Throws(string json) =>
        Should.Throw<JsonException>(() => OccupationWordsLoader.LoadFrom(Stream(json)));

    [Theory]
    [InlineData("""{"taxonomyVersion":"30","words":[]}""", "no wordsVersion")]
    [InlineData("""{"wordsVersion":"1","words":[]}""", "no taxonomyVersion")]
    [InlineData("""{"wordsVersion":"1","taxonomyVersion":"30"}""", "list no words")]
    [InlineData("""{"wordsVersion":"1","taxonomyVersion":"30","words":[]}""", "list no words")]
    public void LoadFrom_AMalformedHeader_ThrowsNamingTheRule(string json, string named) =>
        Should.Throw<InvalidOperationException>(() => OccupationWordsLoader.LoadFrom(Stream(json)))
            .Message.ShouldContain(named);

    [Theory]
    [InlineData("null", "empty word at entry 1")]
    [InlineData("""{"word":" - ","conceptIds":["aaaa_bbb_ccc"]}""", "empty word at entry 1")]
    [InlineData("""{"word":"EXEMPEL-YRKE","conceptIds":["aaaa_bbb_ccc"]}""", "repeat a word at entry 1")]
    [InlineData("""{"word":"Annat yrke"}""", "without occupation names at entry 1")]
    [InlineData("""{"word":"Annat yrke","conceptIds":[]}""", "without occupation names at entry 1")]
    [InlineData("""{"word":"Annat yrke","conceptIds":["not an id"]}""", "invalid concept id at entry 1")]
    [InlineData("""{"word":"Annat yrke","conceptIds":[null]}""", "invalid concept id at entry 1")]
    [InlineData("""{"word":"Annat yrke","conceptIds":["aaaa_bbb_ccc"],"refused":""}""", "refusal without a reason at entry 1")]
    public void LoadFrom_AMalformedEntry_ThrowsNamingTheRuleAndThePosition(string entry, string named) =>
        Should.Throw<InvalidOperationException>(() => OccupationWordsLoader.LoadFrom(Stream(Artefact(
                $$"""{"word":"Exempelyrke","conceptIds":["aaaa_bbb_ccc"]},{{entry}}"""))))
            .Message.ShouldContain(named);

    private static string Artefact(string entries) =>
        $$"""{"wordsVersion":"1","taxonomyVersion":"30","words":[{{entries}}]}""";

    private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));
}
