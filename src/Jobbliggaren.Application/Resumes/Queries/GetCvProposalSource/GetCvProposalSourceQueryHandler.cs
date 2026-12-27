using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Commands.ImportResume;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Domain.Resumes.Parsing;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource;

/// <summary>
/// Finds the import the match setup may offer proposals from, wherever in the product the CV was uploaded.
///
/// <para><b>Which imports count.</b> One that waits for review, or one that became a CV the user still has.
/// A promoted import outlives a deleted CV until the retention sweep, so the CV itself is checked: a user who
/// deleted it is not offered what it said. A discarded import never counts. The latest upload wins, except that
/// one still waiting for review with nothing to propose, such as a scanned file, gives way to an earlier one. One left in review before a CV
/// the user saved later does not count either: the saved CV outlives its own import, which is swept first.</para>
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
    // Bounds the read. Further back than this, an earlier CV is no longer looked for.
    private const int MaxImports = 20;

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
        var imports = await db.ParsedResumes
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(p => p.JobSeekerId == jobSeekerId
                        && ((p.Status == ParsedResumeStatus.PendingReview
                             && p.DeletedAt == null
                             && !db.Resumes.Any(r => r.JobSeekerId == jobSeekerId
                                                     && r.SourceParsedResumeId != null
                                                     && r.DeletedAt == null
                                                     && r.CreatedAt > p.CreatedAt))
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
                p.Confidence,
                IsStored = db.ResumeFiles.Any(f => f.JobSeekerId == jobSeekerId && f.ParsedResumeId == p.Id),
                Occupations = EF.Property<List<ProposedOccupation>>(p, "_occupationProposals"),
                Skills = EF.Property<List<ProposedSkill>>(p, "_skillProposals"),
            })
            .Take(MaxImports)
            .ToListAsync(cancellationToken);

        var sources = imports
            .Select(p => new CvProposalSourceDto(
                p.Id,
                p.SourceFileName,
                p.Status == ParsedResumeStatus.Promoted,
                p.Occupations.Any(ProposableOccupations.MayPropose),
                p.Skills.Any(s => !neverProposedSkills.Contains(s.ConceptId)),
                p.IsStored || WasReadWhole(p.Confidence),
                UnreadPartsDto.From(p.Confidence.Unread)))
            .ToList();

        return sources.FirstOrDefault(s => s.IsSaved || s.HasOccupationProposals || s.HasSkillProposals)
            ?? sources.FirstOrDefault();
    }

    private static bool WasReadWhole(ParseConfidence confidence) =>
        !confidence.Unread.Any
        && confidence.Fallback is not (ParseFallbackReason.ScannedImageNoText or ParseFallbackReason.ExtractionFailed);
}
