using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.RecentJobSearches.Common;
using Jobbliggaren.Domain.Common;
using Jobbliggaren.Domain.JobSeekers;
using Mediator;
using Microsoft.EntityFrameworkCore;

namespace Jobbliggaren.Application.JobSeekers.Commands.UpdateMatchPreferences;

/// <summary>
/// Lays the request's parts over the stored preferences (ADR 0147). The value object's
/// <c>With*</c> methods own the combining and every invariant; this handler only sequences them,
/// returns the first failure with nothing set, and hands the result to the aggregate once. It reads
/// the row it writes, so an ADR 0146 replay lays the same parts over the competing commit.
/// <para>
/// <b>#2512 — removing a religious occupation deletes the matches it gave.</b> A stored match with an ad in one of
/// <see cref="ReligiousOccupationGroups"/> says what the choice said, so it does not outlive the choice. Tracked
/// <c>RemoveRange</c> in the save that removes the occupation, so the <c>xmin</c> token orders it against
/// <c>BackgroundMatchingJob</c> as it orders a consent withdrawal (ADR 0208): a scan that commits first makes this
/// command replay on a fresh read, and a scan that commits last conflicts and reads the new preferences.
/// </para>
/// </summary>
public sealed class UpdateMatchPreferencesCommandHandler(
    IAppDbContext db,
    ICurrentUser currentUser,
    IDateTimeProvider clock)
    : ICommandHandler<UpdateMatchPreferencesCommand, Result>
{
    public async ValueTask<Result> Handle(
        UpdateMatchPreferencesCommand command, CancellationToken cancellationToken)
    {
        if (!currentUser.UserId.HasValue)
            return Result.Failure(
                DomainError.Validation("JobSeeker.Unauthorized", "Användaren är inte autentiserad."));

        var jobSeeker = await db.JobSeekers
            .FirstOrDefaultAsync(js => js.UserId == currentUser.UserId.Value, cancellationToken);

        if (jobSeeker is null)
            return Result.Failure(
                DomainError.NotFound("JobSeeker", currentUser.UserId.Value));

        var preferences = jobSeeker.MatchPreferences;
        foreach (var applyPart in PartsOf(command))
        {
            var result = applyPart(preferences);
            if (result.IsFailure)
                return Result.Failure(result.Error);
            preferences = result.Value;
        }

        var removedReligiousGroups = jobSeeker.MatchPreferences.PreferredOccupationGroups
            .Except(preferences.PreferredOccupationGroups, StringComparer.Ordinal)
            .Where(ReligiousOccupationGroups.ConceptIds.Contains)
            .ToList();

        jobSeeker.UpdateMatchPreferences(preferences, clock);

        if (removedReligiousGroups.Count > 0)
        {
            // Every status: an ended or erased ad keeps its occupation group, and so does the match with it.
            var matches = await (
                    from match in db.UserJobAdMatches
                    where match.UserId == jobSeeker.UserId
                    join ad in db.JobAds on match.JobAdId equals ad.Id
                    where ad.OccupationGroupConceptId != null
                          && removedReligiousGroups.Contains(ad.OccupationGroupConceptId)
                    select match)
                .ToListAsync(cancellationToken);
            db.UserJobAdMatches.RemoveRange(matches);
        }

        return Result.Success();
    }

    private static IEnumerable<Func<MatchPreferences, Result<MatchPreferences>>> PartsOf(
        UpdateMatchPreferencesCommand command)
    {
        if (command.Occupations is { } occupations)
        {
            yield return occupations.PreferredOccupationExperience is null
                ? p => p.WithOccupations(occupations.PreferredOccupationGroups)
                : p => p.WithOccupations(
                    occupations.PreferredOccupationGroups,
                    occupations.PreferredOccupationExperience
                        .OfType<OccupationExperienceInput>()
                        .Select(e => new OccupationExperience(e.ConceptId, e.Years)));
        }

        if (command.Skills is { } skills)
            yield return p => p.WithSkills(skills.PreferredSkills);

        if (command.Locations is { } locations)
            yield return p => p.WithLocations(
                locations.PreferredRegions, locations.PreferredMunicipalities, locations.PreferredRemote);

        if (command.EmploymentTypes is { } employmentTypes)
            yield return p => p.WithEmploymentTypes(employmentTypes.PreferredEmploymentTypes);

        if (command.Experience is { } experience)
            yield return p => p.WithExperienceYears(experience.ExperienceYears);
    }
}
