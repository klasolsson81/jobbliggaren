using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;

namespace Jobbliggaren.Application.UnitTests.Taxonomy;

/// <summary>
/// The real index, deriver and searcher over the committed snapshot, the frozen map and the words, without a
/// database: the tree is the one the seeder writes and <c>TaxonomyReadModel</c> reads back
/// (<c>OccupationNameIndexEquivalenceTests</c> holds the index over the database to the same files).
/// </summary>
internal static class SnapshotOccupations
{
    internal static readonly OccupationWords Words = OccupationWordsLoader.Load();

    internal static readonly OccupationNameIndex Index = new(new SnapshotTree(), Words);

    internal static readonly OccupationCodeDeriver Deriver = NewDeriver(Index);

    internal static readonly OccupationSearcher Searcher = new(Index);

    internal static OccupationCodeDeriver NewDeriver(OccupationNameIndex index) =>
        new(index, new LocalTextAnalyzer(new SnowballStemmer()), OccupationNameHeadRuleLoader.Load(), OccupationTitleFormLoader.Load());

    internal static OccupationNameIndex NewIndex(OccupationWords words) => new(new SnapshotTree(), words);

    private sealed class SnapshotTree : ITaxonomyReadModel
    {
        private static readonly TaxonomyTreeDto Tree = new(
            Regions: [],
            OccupationFields: [.. TaxonomySnapshotLoader.Load().OccupationFields.Select(field => new TaxonomyOccupationFieldDto(
                field.ConceptId,
                field.Label,
                [.. field.Occupations.Select(o => new TaxonomyOccupationDto(o.ConceptId, o.Label))],
                [.. (field.OccupationGroups ?? []).Select(g => new TaxonomyOccupationGroupDto(g.ConceptId, g.Label))]))],
            EmploymentTypes: [],
            WorktimeExtents: []);

        public ValueTask<TaxonomyTreeDto> GetTreeAsync(CancellationToken cancellationToken) => new(Tree);

        public ValueTask<IReadOnlyList<TaxonomyLabelDto>> ResolveLabelsAsync(
            IReadOnlyList<string> conceptIds, CancellationToken cancellationToken) => throw OnlyTheTree();

        public ValueTask<IReadOnlyList<TaxonomySuggestionDto>> SuggestByPrefixAsync(
            string prefix, int limit, CancellationToken cancellationToken) => throw OnlyTheTree();

        public ValueTask<IReadOnlyList<string>> GetRelatedOccupationGroupsAsync(
            IReadOnlyList<string> ssyk4ConceptIds, CancellationToken cancellationToken) => throw OnlyTheTree();

        public ValueTask<IReadOnlyList<string>> GetContainingRegionsAsync(
            IReadOnlyList<string> municipalityConceptIds, CancellationToken cancellationToken) => throw OnlyTheTree();

        public ValueTask<IReadOnlyList<string>> GetContainingOccupationFieldsAsync(
            IReadOnlyList<string> occupationGroupConceptIds, CancellationToken cancellationToken) => throw OnlyTheTree();

        private static NotSupportedException OnlyTheTree() => new("OccupationNameIndex only reads GetTreeAsync.");
    }
}
