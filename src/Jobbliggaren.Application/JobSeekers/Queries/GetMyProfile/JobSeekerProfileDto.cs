using Jobbliggaren.Domain.JobSeekers;

namespace Jobbliggaren.Application.JobSeekers.Queries.GetMyProfile;

public sealed record JobSeekerProfileDto(
    Guid Id,
    string Language,
    // ADR 0080 Vag 4 PR-6 — background-match notification consent (opt-in, GDPR Art. 6/7,
    // default OFF per PR-1) + the digest cadence, projected here so the settings toggle +
    // cadence picker pre-fill the user's current state. The consent TIMESTAMPS (Art. 7
    // evidence) are deliberately NOT projected; the UI needs only the enabled flag + cadence
    // (data-minimal). (TD-115: the legacy EmailNotifications/WeeklySummary projections were
    // retired alongside the flags — they gated no email path.)
    bool BackgroundMatchNotificationsEnabled,
    DigestCadence DigestCadence,
    // ADR 0217 (#1665) — the six mails, each on or off, so the E-postnotiser switches pre-fill. Their stamps, the
    // carried-over mark and the older e-mail consent's history are not projected (data-minimal).
    bool FollowedCompanyNotificationsEnabled,
    bool CriterionAdMailConsentEnabled,
    bool TopMatchMailEnabled,
    bool StrongMatchReportMailEnabled,
    bool GoodMatchReportMailEnabled,
    bool TopMatchReportMailEnabled,
    // ADR 0188 (#2265) — whether the junior quick link shows in the /jobb hero, as on/off and never the stamp.
    bool JuniorQuickLinkEnabled,
    DateTimeOffset CreatedAt,
    // F4-12 (ADR 0076) — derived signal for the setup nudge: true once the user
    // has stated at least one desired occupation-group. Drives the "ange vilka
    // yrken du söker inom"-affordance (no stored flag; empty preferences = false).
    bool HasStatedDesiredOccupation,
    IReadOnlyList<string> PreferredOccupationGroups,
    IReadOnlyList<string> PreferredRegions,
    IReadOnlyList<string> PreferredEmploymentTypes,
    IReadOnlyList<string> PreferredMunicipalities,
    bool PreferredRemote,
    IReadOnlyList<string> PreferredSkills,
    IReadOnlyList<OccupationExperienceDto> PreferredOccupationExperience)
{
    public static JobSeekerProfileDto FromDomain(JobSeeker js) => new(
        js.Id.Value,
        js.Preferences.Language,
        js.Preferences.BackgroundMatchNotificationsEnabled,
        js.Preferences.DigestCadence,
        js.Preferences.FollowedCompanyNotificationsEnabled,
        js.Preferences.CriterionAdMailConsentEnabled,
        js.Preferences.TopMatchMailEnabled,
        js.Preferences.StrongMatchReportMailEnabled,
        js.Preferences.GoodMatchReportMailEnabled,
        js.Preferences.TopMatchReportMailEnabled,
        js.Preferences.JuniorQuickLinkOffAt is null,
        js.CreatedAt,
        js.MatchPreferences.PreferredOccupationGroups.Count > 0,
        js.MatchPreferences.PreferredOccupationGroups,
        js.MatchPreferences.PreferredRegions,
        js.MatchPreferences.PreferredEmploymentTypes,
        js.MatchPreferences.PreferredMunicipalities,
        js.MatchPreferences.PreferredRemote,
        js.MatchPreferences.PreferredSkills,
        [.. js.MatchPreferences.PreferredOccupationExperience
            .Select(e => new OccupationExperienceDto(e.ConceptId, e.Years))]);
}

/// <summary>
/// Read projection of one per-occupation experience overlay entry (ADR 0079-amendment) —
/// the {conceptId, years} the FE reads to pre-fill the wizard's year input. Non-PII.
/// </summary>
public sealed record OccupationExperienceDto(string ConceptId, int? Years);
