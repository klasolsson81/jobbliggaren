namespace Jobbliggaren.Application.Common.Abstractions;

/// <summary>
/// The content of the periodic report (#1665, ADR 0211): one mail per recipient and period, with one section per
/// source. A section is null when its own gate is closed or it has nothing new, and a null section leaves no trace in
/// the mail. The recipient's address is never here; the sender takes it as a separate argument.
/// </summary>
public sealed record PeriodicReportEmail(
    MatchReportContent? Matches,
    FollowedCompanyReportContent? FollowedCompanies,
    CriterionReportContent? CriterionAds)
{
    /// <summary>The most ads one section lists. The rest are a number and a link.</summary>
    public const int MaxItemsPerSection = 10;
}

/// <summary>One ad in the report: its public title and employer name. No grade, score, id or organisation number.</summary>
public sealed record PeriodicReportAdItem(string JobTitle, string CompanyName);

/// <summary>
/// How many ads a section stands for, and the highest number the mail may state exactly. Above it the exact number would
/// promise rows the reader cannot open (ADR 0120), so the mail says "fler än" the limit instead.
/// </summary>
public sealed record PeriodicReportCount(int Total, int Limit)
{
    public bool IsAboveLimit => Total > Limit;

    /// <summary>
    /// The limit is what the linked page shows. When rows the section does not count fill that page
    /// (<paramref name="pageIsCrowded"/>), it is what the mail itself lists.
    /// </summary>
    public static PeriodicReportCount Of(int total, int pageLimit, bool pageIsCrowded) =>
        new(total, pageIsCrowded ? PeriodicReportEmail.MaxItemsPerSection : pageLimit);
}

/// <summary>The recipient's new Strong matches, newest first, and how many Good and Top ones they got besides.</summary>
public sealed record MatchReportContent(
    IReadOnlyList<PeriodicReportAdItem> Items, PeriodicReportCount Count, OtherMatchCounts? Others = null);

/// <summary>
/// How many Good and Top matches the recipient got since their last report. Numbers only: neither is ever listed here,
/// and neither causes a report. At least one of them is above zero. <paramref name="Limit"/> is how many of them the
/// matches page can show; above it the mail says "fler än" the limit for the two together.
/// </summary>
public sealed record OtherMatchCounts(int Good, int Top, int Limit)
{
    public bool IsAboveLimit => Good + Top > Limit;
}

/// <summary>New ads from the companies the recipient follows, newest first.</summary>
public sealed record FollowedCompanyReportContent(
    IReadOnlyList<PeriodicReportAdItem> Items,
    PeriodicReportCount Count,
    FollowedCompanyFilterSummary? FilterSummary = null);

/// <summary>
/// New ads from the recipient's Branschbevakningar, newest first (ADR 0211 D6). An allow-list: title, employer name and
/// count. Never a grade, an organisation number, or a watch's name, id or codes.
/// </summary>
public sealed record CriterionReportContent(IReadOnlyList<PeriodicReportAdItem> Items, PeriodicReportCount Count);

/// <summary>
/// That the followed companies' section may be narrowed by the recipient's own filters, so the mail can say so.
/// <para>
/// It covers <b>all</b> of the recipient's active watches, not only those with an ad in this mail: a watch whose filter
/// held back every ad contributes no rows, and a summary over the contributing watches would stay silent about it.
/// <see cref="OnlyMatchedActive"/> is set only when the recipient can be assessed, since the filter does nothing
/// otherwise. Booleans only: a place name would be false as soon as two watches differ, and would send a preference to
/// the mail provider for no benefit.
/// </para>
/// </summary>
public sealed record FollowedCompanyFilterSummary(
    bool OnlyMatchedActive,
    bool LocationFilterActive);
