using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2365, K3 (A): the skill concepts never proposed from a CV, through the real loader, against the
/// committed artefact, the v30 skill taxonomy and the selection the membership was read from, each read
/// independently as raw JSON. security-auditor signs the membership, so a change to it fails here until
/// the reading is redone and her signature moves with it.
/// </summary>
public sealed class NeverProposedSkillConceptsArtefactTests
{
    private const string ArtefactResourceName =
        "Jobbliggaren.Infrastructure.Taxonomy.never-proposed-skill-concepts.v30.json";

    private const string TaxonomyResourceName = "Jobbliggaren.Infrastructure.Taxonomy.jobad-skill-taxonomy.v30.json";

    private const string AdditionsResourceName = "Jobbliggaren.Infrastructure.Taxonomy.skill-additions.v30.json";

    private const string SelectionResourceName =
        "Jobbliggaren.Application.UnitTests.Taxonomy.never-proposed-skill-concepts.selection.v30.json";

    // SHA-256 over the member concept ids, sorted ordinally and joined by a line feed. The signature
    // recorded in the ADR 0079 STEG 3 amendment names this value.
    private const string SignedMembership = "99103C3FCEB51AFD47C01833B5B210012E3A5BB982FF6D8412C577684B2F6CF6";

    private const string SignedCategories = "854C0D0AE24DE60F10B194E34A2BDBAD0300E937E93C30B95F20409BDBC2C892";

    // GDPR Art. 9(1), one key per category.
    private static readonly string[] SpecialCategories =
    [
        "racial-or-ethnic-origin", "political-opinions", "religious-or-philosophical-beliefs",
        "trade-union-membership", "genetic-data", "biometric-data", "health", "sex-life-or-sexual-orientation",
    ];

    private static readonly string[] AdditionLists = ["synonyms", "adopted", "own"];

    private static readonly Lazy<NeverProposedSkillConcepts> Loaded = new(NeverProposedSkillConceptsLoader.Load);

    private static readonly Lazy<List<Member>> Members = new(ReadMembers);

    private static readonly Lazy<List<Concept>> Taxonomy = new(ReadTaxonomy);

    // The lapse trigger: the membership was read against taxonomy version 30. A taxonomy refresh fails
    // here until every concept of the new version has been read and the list re-signed.
    [Fact]
    public void TheMembership_WasReadAgainstTaxonomyVersion30()
    {
        using var artefact = JsonDocument.Parse(Infrastructure(ArtefactResourceName));
        using var taxonomy = JsonDocument.Parse(Infrastructure(TaxonomyResourceName));
        using var selection = JsonDocument.Parse(Selection());

        artefact.RootElement.GetProperty("listVersion").GetString().ShouldBe("1");
        artefact.RootElement.GetProperty("taxonomyVersion").GetString().ShouldBe("30");
        taxonomy.RootElement.GetProperty("taxonomyVersion").GetString().ShouldBe("30");
        selection.RootElement.GetProperty("taxonomyVersion").GetString().ShouldBe("30");

        var loaded = JobAdSkillTaxonomyLoader.Load()
            .Select(c => new Concept(
                c.ConceptId, c.PreferredLabel, [.. c.Synonyms.Prepend(c.PreferredLabel).Select(s => s.Trim())]))
            .ToList();

        loaded.ShouldNotBeEmpty();
        loaded.Select(Fingerprint).ShouldBe(Taxonomy.Value.Select(Fingerprint));
    }

    [Fact]
    public void TheMembership_IsTheSignedOne()
    {
        var ids = Members.Value.Select(m => m.ConceptId).Order(StringComparer.Ordinal);

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', ids))))
            .ShouldBe(SignedMembership);
    }

    // The ids the replay's cohort statement binds (ADR 0197) are the signed membership too.
    [Fact]
    public void TheIdsHandedToTheReplaysStatement_AreTheSignedMembership()
    {
        var ids = NeverProposedSkillConceptsLoader.LoadConceptIds().Order(StringComparer.Ordinal);

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', ids))))
            .ShouldBe(SignedMembership);
    }

    [Fact]
    public void EveryMembersCategory_IsTheSignedOne()
    {
        var pairs = Members.Value.Select(m => $"{m.ConceptId} {m.Category}").Order(StringComparer.Ordinal);

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', pairs))))
            .ShouldBe(SignedCategories);
    }

    [Fact]
    public void EveryMember_IsAConceptOfTheTaxonomy_UnderItsPreferredLabel()
    {
        var labels = Taxonomy.Value.ToDictionary(c => c.ConceptId, c => c.PreferredLabel, StringComparer.Ordinal);

        Members.Value
            .Where(m => !labels.TryGetValue(m.ConceptId, out var label) || label != m.PreferredLabel)
            .Select(m => m.ConceptId)
            .ShouldBeEmpty();
    }

    [Fact]
    public void EveryMember_NamesASpecialCategory()
    {
        Members.Value.Where(m => !SpecialCategories.Contains(m.Category)).Select(m => m.ConceptId).ShouldBeEmpty();
    }

    [Fact]
    public void TheMembers_AreSortedOrdinally_AndListedOnce()
    {
        var ids = Members.Value.Select(m => m.ConceptId).ToList();

        ids.ShouldBe(ids.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal));
    }

    // The resolver's exact-label path answers a Skills item with every concept that carries the item as
    // its label or as a synonym. A concept left out beside a member it shares a surface with would be
    // proposed for the member's own label.
    [Fact]
    public void AConceptSharingALabelOrASynonymWithAMember_IsAMember()
    {
        var members = Members.Value.Select(m => m.ConceptId).ToHashSet(StringComparer.Ordinal);
        var memberSurfaces = Taxonomy.Value
            .Where(c => members.Contains(c.ConceptId))
            .SelectMany(c => c.Surfaces)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        memberSurfaces.ShouldNotBeEmpty();
        Taxonomy.Value
            .Where(c => !members.Contains(c.ConceptId) && c.Surfaces.Any(memberSurfaces.Contains))
            .Select(c => c.ConceptId)
            .ShouldBeEmpty();
    }

    [Fact]
    public void TheLoadedSet_HoldsExactlyTheArtefactsConcepts()
    {
        var members = Members.Value.Select(m => m.ConceptId).ToHashSet(StringComparer.Ordinal);
        var probed = Taxonomy.Value.Select(c => c.ConceptId).Concat(members).Distinct(StringComparer.Ordinal).ToList();

        probed.Count.ShouldBeGreaterThan(members.Count);
        probed.Where(id => Loaded.Value.Contains(id) != members.Contains(id)).ShouldBeEmpty();
    }

    // Klas's two examples in K3 (A), and the concepts security-auditor named on 2026-11-30.
    [Theory]
    [InlineData("43Qr_j5v_RHo", "politik")]
    [InlineData("AVfY_mxB_iyd", "Facklig organisation")]
    [InlineData("L7gg_fq6_YEB", "islam")]
    [InlineData("XGnN_sQY_jpT", "kristendom")]
    [InlineData("834W_Q6V_wcp", "judendom")]
    [InlineData("f5V7_5RN_9Ac", "hinduism")]
    [InlineData("VNwc_D46_ACZ", "autism")]
    [InlineData("7Akv_zPB_Yd5", "teckenspråk")]
    [InlineData("i4ik_vPm_uGP", "romani")]
    [InlineData("x88R_UV2_3oR", "jiddisch")]
    [InlineData("DNUF_ngb_TGE", "HBTQI-kompetens")]
    [InlineData("en5D_6eC_eCG", "Sexuell hälsa")]
    public void ANamedConcept_IsAMember(string conceptId, string label)
    {
        Members.Value.ShouldContain(m => m.ConceptId == conceptId && m.PreferredLabel == label);
        Loaded.Value.Contains(conceptId).ShouldBeTrue();
    }

    // Only the proposal is withheld. The resolver, which also backs the user's own additions and the
    // labels of saved skills, still knows every member.
    [Fact]
    public void TheResolver_StillResolvesEveryMember()
    {
        var resolver = new SkillResolver(new SkillTaxonomyIndex(new LocalTextAnalyzer(new SnowballStemmer())));
        var members = Members.Value.Select(m => m.ConceptId).ToList();

        resolver.ResolveLabels(members, CancellationToken.None)
            .Select(r => r.ConceptId)
            .Order(StringComparer.Ordinal)
            .ShouldBe(members.Order(StringComparer.Ordinal));
    }

    // The membership is a reading of candidates, and the candidates are what the committed terms find:
    // a term matches a concept when it occurs, ignoring case, in the preferred label or in a synonym.
    // Every candidate is either a member or listed as read and left out. A term added without reading
    // what it finds, a member dropped without being listed as left out, and a taxonomy refresh that
    // adds a concept a term reaches all fail here.
    [Fact]
    public void TheSelection_FindsExactlyTheMembersAndTheConceptsReadAndLeftOut()
    {
        using var selection = JsonDocument.Parse(Selection());
        var terms = selection.RootElement.GetProperty("terms").EnumerateArray().Select(t => t.GetString()!).ToList();
        var leftOut = selection.RootElement.GetProperty("readAndLeftOut").EnumerateArray()
            .Select(e => (ConceptId: e.GetProperty("conceptId").GetString()!, Label: e.GetProperty("preferredLabel").GetString()!))
            .ToList();
        var members = Members.Value.Select(m => m.ConceptId).ToHashSet(StringComparer.Ordinal);
        var labels = Taxonomy.Value.ToDictionary(c => c.ConceptId, c => c.PreferredLabel, StringComparer.Ordinal);

        terms.ShouldNotBeEmpty();
        terms.ShouldAllBe(term => !string.IsNullOrWhiteSpace(term));
        leftOut.Where(e => !labels.TryGetValue(e.ConceptId, out var label) || label != e.Label)
            .Select(e => e.ConceptId).ShouldBeEmpty();
        leftOut.Select(e => e.ConceptId).Where(members.Contains).ShouldBeEmpty();

        var candidates = Taxonomy.Value
            .Where(c => c.Surfaces.Any(surface => terms.Any(term => surface.Contains(term, StringComparison.OrdinalIgnoreCase))))
            .Select(c => c.ConceptId)
            .Order(StringComparer.Ordinal)
            .ToList();

        candidates.ShouldBe(members.Concat(leftOut.Select(e => e.ConceptId)).Order(StringComparer.Ordinal));
    }

    // #2368, ADR 0213. The pins above read JobTech's snapshot, so they do not see our own additions to it. The
    // three below hold the additions to the same rules.
    [Fact]
    public void NoAddition_NamesAMember()
    {
        var members = Members.Value.Select(m => m.ConceptId).ToHashSet(StringComparer.Ordinal);

        Additions().Select(a => a.ConceptId).Where(members.Contains).ShouldBeEmpty();
    }

    [Fact]
    public void NoAddition_SharesASurfaceWithAMember()
    {
        var members = Members.Value.Select(m => m.ConceptId).ToHashSet(StringComparer.Ordinal);
        var memberSurfaces = Taxonomy.Value
            .Where(c => members.Contains(c.ConceptId))
            .SelectMany(c => c.Surfaces)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        memberSurfaces.ShouldNotBeEmpty();
        Additions().SelectMany(a => a.Surfaces).Where(memberSurfaces.Contains).ShouldBeEmpty();
    }

    [Fact]
    public void TheSelectionTerms_FindNoAddition()
    {
        using var selection = JsonDocument.Parse(Selection());
        var terms = selection.RootElement.GetProperty("terms").EnumerateArray().Select(t => t.GetString()!).ToList();

        terms.ShouldNotBeEmpty();
        Additions().SelectMany(a => a.Surfaces)
            .Where(surface => terms.Any(term => surface.Contains(term, StringComparison.OrdinalIgnoreCase)))
            .ShouldBeEmpty();
    }

    private sealed record Member(string ConceptId, string PreferredLabel, string Category);

    private sealed record Concept(string ConceptId, string PreferredLabel, IReadOnlyList<string> Surfaces);

    private static List<Member> ReadMembers()
    {
        using var document = JsonDocument.Parse(Infrastructure(ArtefactResourceName));
        return
        [
            .. document.RootElement.GetProperty("concepts").EnumerateArray().Select(e => new Member(
                e.GetProperty("conceptId").GetString()!,
                e.GetProperty("preferredLabel").GetString()!,
                e.GetProperty("category").GetString()!)),
        ];
    }

    private static List<Concept> ReadTaxonomy()
    {
        using var document = JsonDocument.Parse(Infrastructure(TaxonomyResourceName));
        return
        [
            .. document.RootElement.GetProperty("skills").EnumerateArray().Select(e =>
            {
                var label = e.GetProperty("preferredLabel").GetString()!;
                var synonyms = e.TryGetProperty("synonyms", out var listed) && listed.ValueKind == JsonValueKind.Array
                    ? listed.EnumerateArray().Select(s => s.GetString()!)
                    : [];
                return new Concept(
                    e.GetProperty("conceptId").GetString()!,
                    label,
                    [.. synonyms.Prepend(label).Select(surface => surface.Trim())]);
            }),
        ];
    }

    private static List<Concept> Additions()
    {
        using var document = JsonDocument.Parse(Infrastructure(AdditionsResourceName));
        List<Concept> additions =
        [
            .. AdditionLists
                .SelectMany(list => document.RootElement.GetProperty(list).EnumerateArray())
                .Select(e =>
                {
                    var label = e.GetProperty("preferredLabel").GetString()!;
                    var texts = e.GetProperty("surfaces").EnumerateArray().Select(s => s.GetProperty("text").GetString()!);
                    return new Concept(e.GetProperty("conceptId").GetString()!, label, [.. texts.Prepend(label)]);
                }),
        ];

        additions.ShouldNotBeEmpty();
        return additions;
    }

    private static string Fingerprint(Concept concept) =>
        string.Join('\u001f', concept.Surfaces.Prepend(concept.PreferredLabel).Prepend(concept.ConceptId));

    private static Stream Infrastructure(string name) =>
        typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Embedded resource {name} is missing.");

    private static Stream Selection() =>
        typeof(NeverProposedSkillConceptsArtefactTests).Assembly.GetManifestResourceStream(SelectionResourceName)
        ?? throw new InvalidOperationException($"Embedded resource {SelectionResourceName} is missing.");
}
