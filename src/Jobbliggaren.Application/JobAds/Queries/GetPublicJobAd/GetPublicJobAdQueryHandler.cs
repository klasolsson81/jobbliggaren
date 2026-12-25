using System.Diagnostics;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Publication;
using Jobbliggaren.Application.JobAds.Requirements;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobAds;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Jobbliggaren.Application.JobAds.Queries.GetPublicJobAd;

/// <summary>
/// The anonymous detail read (ADR 0160): 200 for a Listed ad, the shared neutral 410 for an ended
/// or an erased one, and the unknown-id 404 for an id the public surface never held.
/// </summary>
/// <remarks>
/// Ended and erased answer the SAME 410. Erasure happens only on an Art. 17 request, so a public
/// 410 beside a public "ended" answer would tell every crawler which ads someone asked to have
/// erased (security-auditor, 2026-10-10; Klas accepted).
/// </remarks>
public sealed partial class GetPublicJobAdQueryHandler(
    IAppDbContext db,
    ITaxonomyReadModel taxonomy,
    JobAdRequirementRuleSet requirementRules,
    IDateTimeProvider clock,
    ILogger<GetPublicJobAdQueryHandler> logger)
    : IQueryHandler<GetPublicJobAdQuery, Result<PublicJobAdDto>>
{
    public async ValueTask<Result<PublicJobAdDto>> Handle(
        GetPublicJobAdQuery query, CancellationToken cancellationToken)
    {
        var id = new JobAdId(query.Id);
        var now = clock.UtcNow;

        // The publication facts alone first: the text of an ad that will not be shown is never read.
        var facts = await db.JobAds
            .AsNoTracking()
            .Where(j => j.Id == id)
            .Select(j => new
            {
                j.Status,
                j.ExpiresAt,
                ImportedFrom = j.External != null ? j.External.Source : null,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (facts is null)
            return Result.Failure<PublicJobAdDto>(JobAdErrors.NotFound);

        var state = JobAdPublication.Classify(facts.Status, facts.ExpiresAt, facts.ImportedFrom, now);
        if (state != JobAdPublicationState.Listed)
            return Answer(state);

        // The content, classified again from the same row: the two reads share no transaction, and an
        // erasure committed between them must not be served. A narrow row, never the entity — RawPayload
        // carries the org.nr and the pre-scrub text.
        var row = await db.JobAds
            .AsNoTracking()
            .Where(j => j.Id == id)
            .Select(j => new
            {
                j.Status,
                j.ExpiresAt,
                ImportedFrom = j.External != null ? j.External.Source : null,
                j.Title,
                CompanyName = j.Company.Name,
                j.Description,
                j.Url,
                j.ApplicationUrl,
                j.PublishedAt,
                j.MunicipalityConceptId,
                j.RegionConceptId,
                j.OccupationGroupConceptId,
                j.EmploymentTypeConceptId,
                j.WorktimeExtentConceptId,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
            return Result.Failure<PublicJobAdDto>(JobAdErrors.NotFound);

        state = JobAdPublication.Classify(row.Status, row.ExpiresAt, row.ImportedFrom, now);
        if (state != JobAdPublicationState.Listed)
            return Answer(state);

        // Only a Listed ad reaches the taxonomy port (ADR 0171): the names are for the page, and a 410
        // carries no body. The names come from the second row's ids. Kommun and län also feed the
        // JobPosting; the occupation group is shown on the page only (ADR 0171 D4 never emits it).
        var names = await PublicTaxonomyNames.ResolveAsync(
            taxonomy, [row.MunicipalityConceptId, row.RegionConceptId, row.OccupationGroupConceptId], cancellationToken);

        // Read from the second row too, so the quotes are always pieces of the description served beside them (ADR 0213).
        var quotes = ReadRequirementQuotes(query.Id, row.Description, row.OccupationGroupConceptId);

        return Result.Success(new PublicJobAdDto(
            Id: query.Id,
            Title: row.Title,
            CompanyName: row.CompanyName,
            Description: row.Description,
            Url: row.Url,
            ApplicationUrl: PublicApplicationLink.Admit(row.ApplicationUrl),
            PublishedAt: row.PublishedAt,
            ExpiresAt: row.ExpiresAt,
            MunicipalityConceptId: row.MunicipalityConceptId,
            MunicipalityName: PublicTaxonomyNames.NameOf(names, row.MunicipalityConceptId),
            RegionConceptId: row.RegionConceptId,
            RegionName: PublicTaxonomyNames.NameOf(names, row.RegionConceptId),
            OccupationGroupConceptId: row.OccupationGroupConceptId,
            OccupationGroupName: PublicTaxonomyNames.NameOf(names, row.OccupationGroupConceptId),
            EmploymentTypeConceptId: row.EmploymentTypeConceptId,
            WorktimeExtentConceptId: row.WorktimeExtentConceptId,
            RequirementQuotes: quotes is null ? null : new PublicJobAdRequirementQuotesDto(quotes.Required, quotes.Merits)));
    }

    /// <summary>
    /// The quotes are an addition to a page that is whole without them, so a fault in reading them costs the section
    /// and never the page. The log line names the ad and the kind of fault, and none of the ad's text.
    /// </summary>
    private JobAdRequirementQuotes? ReadRequirementQuotes(Guid jobAdId, string description, string? occupationGroupConceptId)
    {
        try
        {
            return PublicRequirementQuotes.Read(requirementRules, description, occupationGroupConceptId);
        }
        catch (Exception fault)
        {
            LogRequirementQuotesFailed(jobAdId, fault.GetType().Name);
            return null;
        }
    }

    [LoggerMessage(EventId = 5951, Level = LogLevel.Warning,
        Message = "Requirement quotes for job ad {JobAdId} could not be read ({ErrorType}); the page is served without them")]
    private partial void LogRequirementQuotesFailed(Guid jobAdId, string errorType);

    private static Result<PublicJobAdDto> Answer(JobAdPublicationState state) => state switch
    {
        JobAdPublicationState.Ended or JobAdPublicationState.Gone => Result.Failure<PublicJobAdDto>(JobAdErrors.Gone),
        JobAdPublicationState.NotPublic => Result.Failure<PublicJobAdDto>(JobAdErrors.NotFound),
        var other => throw new UnreachableException($"Unmapped non-listed publication state {other}."),
    };
}
