using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2367 — declared unreachable: the committed artefact is well-formed, which
/// <see cref="OccupationNameHeadRuleArtefactTests"/> pins through the real <c>Load()</c>. The malformed
/// streams below assert how the loader degrades if that broke: a malformed artefact stops the load.
/// </summary>
public sealed class OccupationNameHeadRuleLoaderTests
{
    private const string WellFormed =
        """{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"|","alternativeContinuesWhenLowercaseFollowsSeparator":false,"qualifierOpeners":[" - "]}""";

    [Fact]
    public void LoadFrom_AWellFormedStream_LoadsTheRuleItDescribes()
    {
        var rule = OccupationNameHeadRuleLoader.LoadFrom(Stream(WellFormed));

        rule.HeadsOf("Exempelyrke - inriktning|annat yrke, kvar").ShouldBe(["Exempelyrke", "annat yrke, kvar"]);
    }

    [Fact]
    public void LoadFrom_TheJsonNull_Throws() =>
        Should.Throw<InvalidOperationException>(() => OccupationNameHeadRuleLoader.LoadFrom(Stream("null")))
            .Message.ShouldContain("null");

    [Theory]
    [InlineData("not json")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", ",]}""")]
    [InlineData("""{"ruleVersion":"1",/* a comment */"taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", "]}""")]
    public void LoadFrom_WhatIsNotStrictJson_Throws(string json) =>
        Should.Throw<JsonException>(() => OccupationNameHeadRuleLoader.LoadFrom(Stream(json)));

    [Fact]
    public void LoadFrom_AContinuationFlagThatIsNotABoolean_Throws() =>
        Should.Throw<JsonException>(() => OccupationNameHeadRuleLoader.LoadFrom(Stream(
            """{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":"true","qualifierOpeners":[", "]}""")));

    [Theory]
    [InlineData("""{"taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", "]}""", "no ruleVersion")]
    [InlineData("""{"ruleVersion":" ","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", "]}""", "no ruleVersion")]
    [InlineData("""{"ruleVersion":"1","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", "]}""", "no taxonomyVersion")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", "]}""", "no alternativeSeparator")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", "]}""", "no alternativeSeparator")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","qualifierOpeners":[", "]}""", "no alternativeContinuesWhenLowercaseFollowsSeparator")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":null,"qualifierOpeners":[", "]}""", "no alternativeContinuesWhenLowercaseFollowsSeparator")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true}""", "no qualifierOpeners")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[]}""", "no qualifierOpeners")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", ",null]}""", "empty qualifier opener at entry 1")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[" "]}""", "empty qualifier opener at entry 0")]
    [InlineData("""{"ruleVersion":"1","taxonomyVersion":"30","alternativeSeparator":"/","alternativeContinuesWhenLowercaseFollowsSeparator":true,"qualifierOpeners":[", ",": ",", "]}""", "repeats a qualifier opener at entry 2")]
    public void LoadFrom_AMalformedArtefact_ThrowsNamingTheRule(string json, string named) =>
        Should.Throw<InvalidOperationException>(() => OccupationNameHeadRuleLoader.LoadFrom(Stream(json)))
            .Message.ShouldContain(named);

    private static MemoryStream Stream(string json) => new(Encoding.UTF8.GetBytes(json));
}
