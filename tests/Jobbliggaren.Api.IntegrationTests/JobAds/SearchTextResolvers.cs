using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Internal;
using Jobbliggaren.Application.JobAds.Junior;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Infrastructure.JobAds;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Jobbliggaren.Api.IntegrationTests.JobAds;

/// <summary>
/// #2143 — the resolver the search ports take, for tests that construct a port by hand: the real
/// parser, the host's real <see cref="ITaxonomyLabelMatcher"/>, occupation-name lineage and junior field catalog over
/// the scope's own context, with the synonym expander the test controls.
/// </summary>
internal static class SearchTextResolvers
{
    private static readonly Lazy<IOccupationNameLineageProvider> Lineage =
        new(() => new OccupationNameLineageProvider(OccupationNameLineageLoader.Load()));

    /// <param name="clock">The clock the last application day is held against; the host's own when omitted.</param>
    public static JobAdSearchTextResolver For(
        IServiceScope scope, IOccupationSynonymExpander expander, IDateTimeProvider? clock = null) =>
        new(
            new SearchQueryParser(),
            expander,
            scope.ServiceProvider.GetRequiredService<ITaxonomyLabelMatcher>(),
            scope.ServiceProvider.GetRequiredService<IOccupationNameLineageProvider>(),
            scope.ServiceProvider.GetRequiredService<AppDbContext>(),
            scope.ServiceProvider.GetRequiredService<IJuniorFieldCatalog>(),
            clock ?? scope.ServiceProvider.GetRequiredService<IDateTimeProvider>());

    /// <summary>
    /// #2297 — the resolver for the junior IT list's port over a context built without the host's container: the real
    /// parser, the shipped lineage, the label matcher and the junior field catalog the test hands in.
    /// </summary>
    public static JobAdSearchTextResolver ForJuniorList(
        AppDbContext db, IJuniorFieldCatalog juniorFields, ITaxonomyLabelMatcher labels) =>
        new(
            new SearchQueryParser(),
            Substitute.For<IOccupationSynonymExpander>(),
            labels,
            Lineage.Value,
            db,
            juniorFields,
            new MutableFakeDateTimeProvider { UtcNow = DateTimeOffset.UtcNow });
}
