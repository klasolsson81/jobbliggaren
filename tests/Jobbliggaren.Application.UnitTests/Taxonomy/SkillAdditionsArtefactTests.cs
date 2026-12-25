using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// #2368, ADR 0213: the committed <c>skill-additions.v30.json</c>, read as raw JSON beside the skill taxonomy and
/// the refused words. <c>tools/skill-additions/README.md</c> describes how a word is admitted.
/// </summary>
public sealed class SkillAdditionsArtefactTests
{
    private const string AdditionsResourceName = "Jobbliggaren.Infrastructure.Taxonomy.skill-additions.v30.json";

    private const string TaxonomyResourceName = "Jobbliggaren.Infrastructure.Taxonomy.jobad-skill-taxonomy.v30.json";

    private const string RefusedWordsResourceName =
        "Jobbliggaren.Application.UnitTests.Taxonomy.refused-words.v30.json";

    // SHA-256 over one line per surface, "list<tab>conceptId<tab>preferredLabel<tab>text<tab>capitalOnly<tab>
    // notBefore joined by a comma", sorted ordinally and joined by a line feed.
    private const string SignedAdditions = "BDAE05F923AC4F70C687A721CF94A5E5508EB0530781EA63897BE930A416B3E7";

    private static readonly string[] Lists = ["synonyms", "adopted", "own"];

    private static readonly string[] RefusalReasons =
    [
        "says-more", "other-thing", "other-meaning", "ambiguous", "too-rare", "not-a-skill", "special-category",
    ];

    private static readonly Lazy<List<Entry>> Entries = new(ReadEntries);

    private static readonly Lazy<Dictionary<string, string>> TaxonomyLabels = new(ReadTaxonomyLabels);

    // The lapse trigger: a new taxonomy version fails here until every entry has been read against it. A synonym's
    // concept may be relabelled, an adopted concept may have arrived, and an own concept may have got a twin.
    [Fact]
    public void TheAdditions_WereReadAgainstTheSkillTaxonomysVersion()
    {
        using var additions = JsonDocument.Parse(Infrastructure(AdditionsResourceName));
        using var taxonomy = JsonDocument.Parse(Infrastructure(TaxonomyResourceName));

        additions.RootElement.GetProperty("taxonomyVersion").GetString()
            .ShouldBe(taxonomy.RootElement.GetProperty("taxonomyVersion").GetString());
    }

    [Fact]
    public void EverySynonym_NamesAConceptUnderItsCurrentLabel()
    {
        var synonyms = Entries.Value.Where(e => e.List == "synonyms").ToList();

        synonyms.ShouldNotBeEmpty();
        synonyms.Where(e => TaxonomyLabels.Value.GetValueOrDefault(e.ConceptId) != e.PreferredLabel)
            .Select(e => e.ConceptId).ShouldBeEmpty();
    }

    [Fact]
    public void NoAdoptedOrOwnConcept_IsInTheTaxonomy() =>
        Entries.Value.Where(e => e.List != "synonyms" && TaxonomyLabels.Value.ContainsKey(e.ConceptId))
            .Select(e => e.ConceptId).ShouldBeEmpty();

    // A whole CV item that equals a surface resolves to that surface's concept alone, so a surface that gave
    // something before would hide it.
    [Fact]
    public void NoSurface_ResolvedToAnythingWithoutTheAdditions()
    {
        var index = Index(() => SkillAdditions.Empty);

        Surfaces().Where(text => index.ResolveForms(text).Count > 0).ShouldBeEmpty();
    }

    // Append-only.
    [Fact]
    public void EveryShippedConceptId_StillResolvesToItsLabel()
    {
        (string ConceptId, string Label)[] shipped =
        [
            ("jbl-dotnet", ".NET"),
            ("jbl-kubernetes", "Kubernetes"),
            ("jbl-truckkort", "Truckkort"),
            ("rWph_YD6_Pgj", "React"),
        ];

        Index(SkillAdditionsLoader.Load).ResolveLabels(shipped.Select(s => s.ConceptId)).ShouldBe(
            shipped,
            "A user may have stored each of these ids. An id is never renamed or removed: correct the entry instead.");
        Entries.Value.Where(e => e.List != "synonyms").Select(e => e.ConceptId).Except(shipped.Select(s => s.ConceptId))
            .ShouldBeEmpty("A new adopted or own concept goes into the list above when it ships.");
    }

    [Fact]
    public void TheAdditions_AreTheSignedOnes()
    {
        var lines = Entries.Value
            .SelectMany(e => e.Surfaces.Select(s => string.Join(
                '\t', e.List, e.ConceptId, e.PreferredLabel, s.Text, s.CapitalOnly ? "true" : "false", string.Join(',', s.NotBefore))))
            .Order(StringComparer.Ordinal);

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', lines)))).ShouldBe(
            SignedAdditions,
            "security-auditor reads every change to the skill additions before this digest moves.");
    }

    [Fact]
    public void ARefusedWord_IsNoSurface()
    {
        var refused = RefusedWords().Select(w => w.Word).ToHashSet(StringComparer.OrdinalIgnoreCase);

        refused.ShouldNotBeEmpty();
        Surfaces().Where(refused.Contains).ShouldBeEmpty();
    }

    [Fact]
    public void EveryRefusedWord_HasAKnownReasonAndANote()
    {
        var refused = RefusedWords();

        refused.ShouldNotBeEmpty();
        refused.Where(w => string.IsNullOrWhiteSpace(w.Word)
                || !RefusalReasons.Contains(w.Reason)
                || string.IsNullOrWhiteSpace(w.Note))
            .Select(w => w.Word).ShouldBeEmpty();
        refused.GroupBy(w => w.Word, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).Select(g => g.Key)
            .ShouldBeEmpty();
    }

    private static List<string> Surfaces()
    {
        var surfaces = Entries.Value.SelectMany(e => e.Surfaces.Select(s => s.Text)).ToList();
        surfaces.ShouldNotBeEmpty();
        return surfaces;
    }

    private static SkillTaxonomyIndex Index(Func<SkillAdditions> additions) =>
        new(new LocalTextAnalyzer(new SnowballStemmer()), additions);

    private static List<Entry> ReadEntries()
    {
        using var document = JsonDocument.Parse(Infrastructure(AdditionsResourceName));
        return
        [
            .. Lists.SelectMany(list =>
                document.RootElement.GetProperty(list).EnumerateArray().Select(e => new Entry(
                    list,
                    e.GetProperty("conceptId").GetString()!,
                    e.GetProperty("preferredLabel").GetString()!,
                    [
                        .. e.GetProperty("surfaces").EnumerateArray().Select(s => new Surface(
                            s.GetProperty("text").GetString()!,
                            s.GetProperty("capitalOnly").GetBoolean(),
                            s.TryGetProperty("notBefore", out var words)
                                ? [.. words.EnumerateArray().Select(w => w.GetString()!)]
                                : [])),
                    ]))),
        ];
    }

    private static Dictionary<string, string> ReadTaxonomyLabels()
    {
        using var document = JsonDocument.Parse(Infrastructure(TaxonomyResourceName));
        return document.RootElement.GetProperty("skills").EnumerateArray().ToDictionary(
            e => e.GetProperty("conceptId").GetString()!,
            e => e.GetProperty("preferredLabel").GetString()!,
            StringComparer.Ordinal);
    }

    private static List<RefusedWord> RefusedWords()
    {
        using var stream = typeof(SkillAdditionsArtefactTests).Assembly.GetManifestResourceStream(RefusedWordsResourceName)
            ?? throw new InvalidOperationException($"Embedded resource {RefusedWordsResourceName} is missing.");
        using var document = JsonDocument.Parse(stream);
        return
        [
            .. document.RootElement.GetProperty("words").EnumerateArray().Select(w => new RefusedWord(
                w.GetProperty("word").GetString()!,
                w.GetProperty("reason").GetString()!,
                w.GetProperty("note").GetString()!)),
        ];
    }

    private static Stream Infrastructure(string name) =>
        typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly.GetManifestResourceStream(name)
        ?? throw new InvalidOperationException($"Embedded resource {name} is missing.");

    private sealed record Entry(string List, string ConceptId, string PreferredLabel, IReadOnlyList<Surface> Surfaces);

    private sealed record Surface(string Text, bool CapitalOnly, IReadOnlyList<string> NotBefore);

    private sealed record RefusedWord(string Word, string Reason, string Note);
}
