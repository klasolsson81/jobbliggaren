using System.Text.Json;
using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Matching.Taxonomy;

/// <summary>
/// #2368, ADR 0213: the shared skill index with our own additions merged into it, over the embedded taxonomy.
/// </summary>
public sealed class SkillTaxonomyIndexAdditionsTests
{
    private const string TaxonomyResourceName = "Jobbliggaren.Infrastructure.Taxonomy.jobad-skill-taxonomy.v30.json";

    private static readonly LocalTextAnalyzer Analyzer = new(new SnowballStemmer());

    private static readonly Lazy<SkillTaxonomyIndex> Shipped = new(() => new SkillTaxonomyIndex(Analyzer));

    private static readonly Lazy<SkillTaxonomyIndex> Without =
        new(() => new SkillTaxonomyIndex(Analyzer, () => SkillAdditions.Empty));

    [Theory]
    [InlineData("synonyms", "zzzz_zzz_zzz", "MS Excel", "Xyzzy", "a synonym names a concept the taxonomy lacks")]
    [InlineData("synonyms", "5wab_aFK_gdL", "Ms Excel", "Xyzzy", "a synonym's preferredLabel is not the taxonomy's label")]
    [InlineData("adopted", "5wab_aFK_gdL", "Xyzzy", "Xyzzy", "an adopted or own concept is already in the taxonomy")]
    [InlineData("own", "5wab_aFK_gdL", "Xyzzy", "Xyzzy", "an adopted or own concept is already in the taxonomy")]
    [InlineData("synonyms", "5wab_aFK_gdL", "MS Excel", "postgresql", "a surface is already a label or a synonym in the taxonomy")]
    [InlineData("own", "jbl-xyzzy", "windows azure", "windows azure", "a surface is already a label or a synonym in the taxonomy")]
    [InlineData("own", "jbl-xyzzy", "#!", "#!", "a surface has no lexeme")]
    [InlineData("synonyms", "5wab_aFK_gdL", "MS Excel", "Excel (MS)", "a surface has the lexemes of a form the concept already has")]
    public void ACollisionWithTheTaxonomy_StopsTheBuild(
        string list, string conceptId, string label, string surface, string rule)
    {
        var index = new SkillTaxonomyIndex(Analyzer, () => Additions(list, conceptId, label, surface));

        var message = Should.Throw<InvalidOperationException>(() => index.ResolveLabels([])).Message;

        message.ShouldContain(rule);
        message.ShouldContain(conceptId);
    }

    // A plural can have the lexeme of its singular, and an ad may hold either.
    [Fact]
    public void TwoSurfacesWithTheSameLexemes_BothStand()
    {
        Lexemes("xyzzymetoder").SetEquals(Lexemes("xyzzymetod")).ShouldBeTrue();
        var index = new SkillTaxonomyIndex(
            Analyzer, () => Additions("own", "jbl-xyzzy", "xyzzymetod", "xyzzymetod", "xyzzymetoder"));

        foreach (var text in new[] { "vana vid en xyzzymetod", "vana vid xyzzymetoder" })
        {
            var form = index.MatchForms(Lexemes(text), text).Single(f => f.ConceptId == "jbl-xyzzy");
            text.ShouldEndWith(form.MatchedOn);
        }
    }

    // Our form counts where the surface stands as written. JobTech's more specific form still wins its concept.
    [Theory]
    [InlineData("Goda kunskaper i Excel", "Excel")]
    [InlineData("Goda kunskaper i MS Excel", "MS Excel")]
    [InlineData("You will excel at this", null)]
    public void TheMostSpecificFormThatCounts_IsTheOneCited(string text, string? matchedOn)
    {
        var form = Shipped.Value.MatchForms(Lexemes(text), text).SingleOrDefault(f => f.ConceptId == "5wab_aFK_gdL");

        (form?.MatchedOn).ShouldBe(matchedOn);
    }

    [Theory]
    [InlineData(".NET", "jbl-dotnet", ".NET")]
    [InlineData("React", "rWph_YD6_Pgj", "React")]
    [InlineData("Azure", "HKgZ_SWa_vn8", "Windows Azure, molnplattform")]
    [InlineData("Kubernetes", "jbl-kubernetes", "Kubernetes")]
    [InlineData("Excel", "5wab_aFK_gdL", "MS Excel")]
    [InlineData("Agile", "TMVb_DnH_etF", "Agila arbetsmetoder")]
    [InlineData("Truckkort", "jbl-truckkort", "Truckkort")]
    [InlineData("excel", "5wab_aFK_gdL", "MS Excel")]
    [InlineData("react", "rWph_YD6_Pgj", "React")]
    [InlineData("kubernetes", "jbl-kubernetes", "Kubernetes")]
    public void EachTermOfTheIssue_AsALoneCvSkill_GivesItsConceptAndLabel(string skill, string conceptId, string label)
    {
        Without.Value.ResolveForms(skill).ShouldBeEmpty();

        var resolved = new SkillResolver(Shipped.Value).ResolveDetailed([skill], CancellationToken.None)
            .ShouldHaveSingleItem();

        resolved.ConceptId.ShouldBe(conceptId);
        resolved.Label.ShouldBe(label);
    }

    // The only concept is "Entity Framework Core, ramverk", another generation of the product.
    [Fact]
    public void EntityFramework_StillGivesNothing() =>
        new SkillResolver(Shipped.Value).ResolveDetailed(["Entity Framework"], CancellationToken.None).ShouldBeEmpty();

    [Fact]
    public void TheTypeahead_FindsEachAddition()
    {
        var additions = SkillAdditionsLoader.Load();
        var surfaces = additions.Synonyms.Concat(additions.Adopted).Concat(additions.Own)
            .SelectMany(a => a.Surfaces.Select(s => (a.ConceptId, a.PreferredLabel, s.Text)))
            .ToList();

        surfaces.ShouldNotBeEmpty();
        foreach (var (conceptId, label, text) in surfaces)
            Shipped.Value.Search(text.ToLowerInvariant(), max: 20).ShouldContain((conceptId, label));
    }

    // JobTech's labels that hold one of our surfaces as written, and so gain its concept in a text. Each pair has
    // been read: the label names the concept, or a part or a use of it. A new pair is read before it is listed.
    [Fact]
    public void TheJobTechLabels_ThatGainAConcept_AreTheReadOnes()
    {
        string[] read =
        [
            "AZ-204: Developing Solutions for Microsoft Azure -> HKgZ_SWa_vn8",
            "AZ-900: Microsoft Azure Fundamentals -> HKgZ_SWa_vn8",
            "F#.NET -> jbl-dotnet",
            "Microsoft Certified: Azure Administrator Associate -> HKgZ_SWa_vn8",
            "Office UI Fabric React, ramverk -> rWph_YD6_Pgj",
            "Scaled Agile Framework, SAFe -> TMVb_DnH_etF",
        ];

        var gained = new List<string>();
        var lost = new List<string>();
        foreach (var surface in JobTechSurfaces())
        {
            var lexemes = Lexemes(surface);
            var before = Without.Value.MatchForms(lexemes, surface).Select(f => f.ConceptId).ToHashSet(StringComparer.Ordinal);
            var after = Shipped.Value.MatchForms(lexemes, surface).Select(f => f.ConceptId).ToHashSet(StringComparer.Ordinal);
            gained.AddRange(after.Except(before).Select(id => $"{surface} -> {id}"));
            lost.AddRange(before.Except(after).Select(id => $"{surface} -> {id}"));
        }

        lost.ShouldBeEmpty();
        gained.Order(StringComparer.Ordinal).ShouldBe(read);
    }

    private static List<string> JobTechSurfaces()
    {
        using var stream = typeof(SkillTaxonomyIndex).Assembly.GetManifestResourceStream(TaxonomyResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {TaxonomyResourceName} is missing.");
        using var document = JsonDocument.Parse(stream);
        var surfaces = document.RootElement.GetProperty("skills").EnumerateArray()
            .SelectMany(e => e.GetProperty("synonyms").EnumerateArray().Prepend(e.GetProperty("preferredLabel")))
            .Select(s => s.GetString()!)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        surfaces.Count.ShouldBeGreaterThan(20_000);
        return surfaces;
    }

    private static HashSet<string> Lexemes(string text) =>
        Analyzer.ToLexemes(text, TextLanguage.Swedish).ToHashSet(StringComparer.Ordinal);

    private static SkillAdditions Additions(string list, string conceptId, string label, params string[] surfaces)
    {
        SkillAddition[] entries =
            [new(conceptId, label, [.. surfaces.Select(s => new SkillAdditionSurface(s, CapitalOnly: false, []))])];
        return new SkillAdditions(
            "30",
            list == "synonyms" ? entries : [],
            list == "adopted" ? entries : [],
            list == "own" ? entries : []);
    }
}
