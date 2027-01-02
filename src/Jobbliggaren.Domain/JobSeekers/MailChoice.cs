namespace Jobbliggaren.Domain.JobSeekers;

/// <summary>
/// What may be mailed, one value per switch (#1665, ADR 0217). Each is a consent of its own (GDPR Art. 6(1)(a)/7).
/// </summary>
public enum MailChoice
{
    /// <summary>A Top match, mailed when it is found.</summary>
    TopMatch,

    /// <summary>The Top matches of the report.</summary>
    TopMatchInReport,

    /// <summary>The Strong matches of the report.</summary>
    StrongMatchInReport,

    /// <summary>The Good matches of the report.</summary>
    GoodMatchInReport,

    /// <summary>New ads from the companies the user follows, in the report.</summary>
    FollowedCompany,

    /// <summary>New ads from the user's Branschbevakningar, in the report.</summary>
    CriterionAds,
}

public static class MailChoices
{
    /// <summary>The choices that mail matches. They need the background-match consent, and end with it.</summary>
    public static IReadOnlyList<MailChoice> OfMatches { get; } =
    [
        MailChoice.TopMatch,
        MailChoice.TopMatchInReport,
        MailChoice.StrongMatchInReport,
        MailChoice.GoodMatchInReport,
    ];
}
