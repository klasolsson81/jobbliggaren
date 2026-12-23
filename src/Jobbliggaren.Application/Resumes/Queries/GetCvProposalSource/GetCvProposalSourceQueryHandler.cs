using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Domain.Resumes.Parsing;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource;

/// <summary>
/// Finds the import the match setup may offer proposals from, wherever in the product the CV was uploaded.
///
/// <para><b>Which imports count.</b> One that waits for review, or one that became a CV the user still has.
/// A promoted import outlives a deleted CV until the retention sweep, so the CV itself is checked: a user who
/// deleted it is not offered what it said. A discarded import never counts. The latest upload wins.</para>
///
/// <para>Owner-scoped by construction: no client-supplied id. It PROJECTS the plain columns and never
/// materialises the aggregate, for the reason <c>GetParsedResumeSkillsQueryHandler</c> gives.</para>
/// </summary>
public sealed class GetCvProposalSourceQueryHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    INeverProposedSkillConcepts neverProposedSkills)
    : IQueryHandler<GetCvProposalSourceQuery, CvProposalSourceDto?>
{
    public async ValueTask<CvProposalSourceDto?> Handle(
        GetCvProposalSourceQuery query, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return null;

        var jobSeekerId = await db.JobSeekers
            .AsNoTracking()
            .Where(js => js.UserId == currentUser.UserId.Value)
            .Select(js => js.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (jobSeekerId == default)
            return null;

        // Promote() soft-deletes the import, so the global filter is off for the whole statement, the
        // Resumes subquery included. Both DeletedAt conditions are therefore written out.
        var source = await db.ParsedResumes
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(p => p.JobSeekerId == jobSeekerId
                        && ((p.Status == ParsedResumeStatus.PendingReview && p.DeletedAt == null)
                            || (p.Status == ParsedResumeStatus.Promoted
                                && db.Resumes.Any(r => r.JobSeekerId == jobSeekerId
                                                       && r.SourceParsedResumeId == p.Id
                                                       && r.DeletedAt == null))))
            .OrderByDescending(p => p.CreatedAt)
            .Select(p => new
            {
                Id = p.Id.Value,
                p.SourceFileName,
                p.Status,
                Occupations = EF.Property<List<ProposedOccupation>>(p, "_occupationProposals"),
                Skills = EF.Property<List<ProposedSkill>>(p, "_skillProposals"),
            })
            .FirstOrDefaultAsync(cancellationToken);

        return source is null
            ? null
            : new CvProposalSourceDto(
                source.Id,
                source.SourceFileName,
                source.Status == ParsedResumeStatus.Promoted,
                source.Occupations.Count > 0,
                source.Skills.Any(s => !neverProposedSkills.Contains(s.ConceptId)));
    }
}
