using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Common.Exceptions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.Resumes;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.Resumes.Commands.UpdateMasterContent;

public sealed class UpdateMasterContentCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock,
    IFailedAccessLogger failedAccessLogger,
    IResumeReviewReconciler reconciler)
    : ICommandHandler<UpdateMasterContentCommand, Result>
{
    public async ValueTask<Result> Handle(
        UpdateMasterContentCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            throw new UnauthorizedException();

        var jobSeekerId = await db.JobSeekers
            .AsNoTracking()
            .Where(js => js.UserId == currentUser.UserId.Value)
            .Select(js => js.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var resumeId = new ResumeId(command.ResumeId);
        // FindingStatuses is part of the write-path Include contract (Fas 4b PR-4,
        // CTO-bind Q2): UpdateMasterContent stamps staleness on previously-resolved
        // findings IN the same transaction — an unloaded collection would silently
        // skip the stamp.
        var resume = await db.Resumes
            .Include(r => r.Versions)
            .Include(r => r.FindingStatuses)
            .FirstOrDefaultAsync(r => r.Id == resumeId && r.JobSeekerId == jobSeekerId, cancellationToken);

        if (resume is null)
        {
            var exists = await db.Resumes
                .AsNoTracking()
                .AnyAsync(r => r.Id == resumeId, cancellationToken);
            if (exists)
            {
                failedAccessLogger.LogCrossUserAttempt(
                    "Resume", resumeId.Value, currentUser.UserId.Value, "UpdateMasterContent");
            }
            throw new NotFoundException("CV hittades inte.");
        }

        // #2356: links the client did not state stay as they are, so a form that does not show them
        // cannot erase them. Before the guard, so nothing is stored unscanned.
        var submitted = command.Content with
        {
            PersonalInfo = command.Content.PersonalInfo with
            {
                Links = command.Content.PersonalInfo.Links ?? resume.MasterVersion.Content.PersonalInfo.Links,
            },
        };

        // #499 (ADR 0074 Invariant 1): re-run the personnummer guard on the user-submitted
        // content BEFORE it becomes canonical Resume Master content. UpdateMasterContent runs
        // only structural ValidateContent, so without this a personnummer typed into the master
        // edit would reach an unflagged canonical Resume (render/PDF). Same shared guard as
        // promote (highest-priority PII first — before ToDomain/ValidateContent). Owner already
        // resolved above, so this never runs for a cross-user request.
        var guard = ResumeContentPersonnummerGuard.Check(submitted);
        if (guard.IsFailure)
            return guard;

        var content = ResumeContentMapper.ToDomain(submitted);
        var updated = resume.UpdateMasterContent(content, clock);
        if (updated.IsFailure)
            return updated;

        // Fas 4b PR-8 (CTO-bind Q1): reconcile the DEK-free ledger against the NEW
        // content in the same transaction — a manual edit that fixes a finding prunes
        // its Open row (badge decrements); StaleAt stamping on Resolved rows already
        // happened inside UpdateMasterContent. The reconciler completes or THROWS (CTO
        // bind 2026-07-17): a throw propagates past this handler, the unconditional
        // UnitOfWork save never runs, and the tracked content write rolls back with it.
        await reconciler.ReconcileAsync(resume, null, cancellationToken);
        return Result.Success();
    }
}
