using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365, K3 (A) — declared unreachable: the committed artefact is well-formed, which
/// <see cref="NeverProposedSkillConceptsArtefactTests"/> pins through the real <c>Load()</c>. The streams
/// below assert how the loader degrades if that broke: a malformed artefact stops the load, and the
/// error names no concept id and no label.
/// </summary>
public sealed class NeverProposedSkillConceptsLoaderTests
{
    [Fact]
    public void LoadFrom_AWellFormedStream_LoadsItsConceptIds()
    {
        var loaded = NeverProposedSkillConceptsLoader.LoadFrom(Stream(
            """
            {"listVersion":"1","taxonomyVersion":"30","concepts":[
              {"conceptId":"aaa_1","preferredLabel":"en etikett","category":"health"},
              {"conceptId":"bbb_2"}
            ]}
            """));

        loaded.Contains("aaa_1").ShouldBeTrue();
        loaded.Contains("bbb_2").ShouldBeTrue();
        loaded.Contains("ccc_3").ShouldBeFalse();
    }

    [Fact]
    public void LoadFrom_TheJsonNull_Throws() =>
        Should.Throw<InvalidOperationException>(() => NeverProposedSkillConceptsLoader.LoadFrom(Stream("null")))
            .Message.ShouldContain("null");

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"conceptId":"aaa_1"},]}""")]
    [InlineData("""{"listVersion":"1",/* a comment */"taxonomyVersion":"30","concepts":[{"conceptId":"aaa_1"}]}""")]
    public void LoadFrom_WhatIsNotStrictJson_Throws(string json) =>
        Should.Throw<JsonException>(() => NeverProposedSkillConceptsLoader.LoadFrom(Stream(json)));

    [Theory]
    [InlineData("""{"taxonomyVersion":"30","concepts":[{"conceptId":"aaa_1"}]}""", "listVersion")]
    [InlineData("""{"listVersion":" ","taxonomyVersion":"30","concepts":[{"conceptId":"aaa_1"}]}""", "listVersion")]
    [InlineData("""{"listVersion":"1","concepts":[{"conceptId":"aaa_1"}]}""", "taxonomyVersion")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"","concepts":[{"conceptId":"aaa_1"}]}""", "taxonomyVersion")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30"}""", "no concepts")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[]}""", "no concepts")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[null]}""", "invalid concept id at entry 0")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"preferredLabel":"en etikett"}]}""", "invalid concept id at entry 0")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"conceptId":"aaa_1"},{"conceptId":"b.b"}]}""", "invalid concept id at entry 1")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"conceptId":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}]}""", "invalid concept id at entry 0")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"conceptId":"aaa_1\n"}]}""", "invalid concept id at entry 0")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"conceptId":"aaa_1"},{"conceptId":"bbb_2"},{"conceptId":"aaa_1"}]}""", "repeat a concept id at entry 2")]
    public void LoadFrom_AMalformedArtefact_ThrowsNamingTheRule(string json, string named) =>
        Should.Throw<InvalidOperationException>(() => NeverProposedSkillConceptsLoader.LoadFrom(Stream(json)))
            .Message.ShouldContain(named);

    [Theory]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"conceptId":"hemligt id","preferredLabel":"hemlig etikett"}]}""")]
    [InlineData("""{"listVersion":"1","taxonomyVersion":"30","concepts":[{"conceptId":"hemligt_id","preferredLabel":"hemlig etikett"},{"conceptId":"hemligt_id","preferredLabel":"hemlig etikett"}]}""")]
    public void LoadFrom_AMalformedArtefact_NamesNoConceptIdAndNoLabel(string json)
    {
        var message = Should.Throw<InvalidOperationException>(() => NeverProposedSkillConceptsLoader.LoadFrom(Stream(json)))
            .Message;

        message.ShouldNotContain("hemlig");
    }

    private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));
}
