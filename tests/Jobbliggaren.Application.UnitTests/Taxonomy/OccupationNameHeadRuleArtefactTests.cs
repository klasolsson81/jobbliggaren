using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2367: the committed <c>occupation-head-rule.v1.json</c>, read as raw JSON beside the taxonomy
/// snapshot, and through the real loader.
/// </summary>
public sealed class OccupationNameHeadRuleArtefactTests
{
    private const string ArtefactResourceName = "Jobbliggaren.Infrastructure.Taxonomy.occupation-head-rule.v1.json";

    private const string SnapshotResourceName = "Jobbliggaren.Infrastructure.Taxonomy.taxonomy-snapshot.json";

    // SHA-256 over the rule's values joined by a line feed: ruleVersion, taxonomyVersion,
    // alternativeSeparator, the continuation flag as "true" or "false", then each qualifier opener in the
    // file's order. ADR 0201 names this value, and two lines of the counts-only replay lie on either
    // side of the occupation rule boundary when their commits carry different values here (ADR 0197).
    private const string RecordedRule = "E104BBA5B606EFAE953734719682A0ED40E5C40407437C4E51F15E98246D204A";

    // The lapse trigger: the name conventions the rule reads were measured on taxonomy version 30. A
    // snapshot refresh fails here until the conventions have been read again on the new names.
    [Fact]
    public void TheRule_WasReadAgainstTaxonomyVersion30()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));
        using var snapshot = JsonDocument.Parse(Infrastructure(SnapshotResourceName));

        artefact.RootElement.GetProperty("ruleVersion").GetString().ShouldBe("1");
        artefact.RootElement.GetProperty("taxonomyVersion").GetString().ShouldBe("30");
        snapshot.RootElement.GetProperty("taxonomyVersion").GetString().ShouldBe("30");
    }

    [Fact]
    public void TheRule_IsTheRecordedOne()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));
        var root = artefact.RootElement;

        string[] values =
        [
            root.GetProperty("ruleVersion").GetString()!,
            root.GetProperty("taxonomyVersion").GetString()!,
            root.GetProperty("alternativeSeparator").GetString()!,
            root.GetProperty("alternativeContinuesWhenLowercaseFollowsSeparator").GetBoolean() ? "true" : "false",
            .. root.GetProperty("qualifierOpeners").EnumerateArray().Select(opener => opener.GetString()!),
        ];

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values))))
            .ShouldBe(RecordedRule);
    }

    [Fact]
    public void TheArtefact_HoldsEachKeyOfTheDigestOnceAndNoOther()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));

        artefact.RootElement.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal).ShouldBe(
        [
            "alternativeContinuesWhenLowercaseFollowsSeparator", "alternativeSeparator", "qualifierOpeners",
            "ruleVersion", "taxonomyVersion",
        ]);
    }

    [Fact]
    public void TheCommittedArtefact_LoadsThroughTheRealLoader()
    {
        OccupationNameHeadRuleLoader.Load()
            .HeadsOf("Exempelledare, exempeltjänst/Exempelchef: exempel (inom exempel)")
            .ShouldBe(["Exempelledare", "Exempelchef"]);
    }

    private static Stream Infrastructure(string resourceName) =>
        typeof(OccupationNameHeadRuleLoader).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource {resourceName} is missing.");
}
