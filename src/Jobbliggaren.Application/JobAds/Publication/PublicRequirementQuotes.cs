using Jobbliggaren.Application.JobAds.Requirements;
using Jobbliggaren.Domain.Privacy;

namespace Jobbliggaren.Application.JobAds.Publication;

/// <summary>
/// The one gate between the requirement reader and the anonymous public read (#2484, ADR 0213): it gives what the ad
/// says it requires and calls a merit, or null when there is nothing to show.
/// </summary>
/// <remarks>
/// <para>
/// <b>Null for the groups the catalogue offers no filter for</b>
/// (<see cref="OccupationGroupsWithoutPublicFilter"/>): their ads can describe the person who is to receive the
/// assistance, health included, and a list of what is asked for would put that description first. An ad without a
/// group is withheld too, because nothing says it is not one of them.
/// </para>
/// <para>
/// <b>A quote is given whole or left out, never rewritten.</b> Each one must be found in the description as it
/// stands, character for character, or it is dropped.
/// </para>
/// <para>
/// <b>A quote that points at a person is dropped; its neighbours stay.</b> The aggregate has already scrubbed the
/// stored text with the same two recognisers, so normally only what the scrub left is there to find: its marker, and
/// the asterisks of a masked identity number. The recognisers run again so that a tightened one reaches every stored
/// row at once, as in <see cref="PublicApplicationLink"/>. A sentence with a contact word is dropped as well: the
/// reader ends a list at such a line, and this is the same rule for a sentence outside a list. A bare name with no
/// contact word cannot be told from any other words and is not caught. Nothing here logs.
/// </para>
/// </remarks>
internal static class PublicRequirementQuotes
{
    /// <summary>
    /// The fewest asterisks a masked identity number leaves: the mask turns every digit into one and keeps the rest, and
    /// the shortest form of the number has ten digits. Counted over the whole quote, because the number may have been
    /// written with gaps.
    /// </summary>
    internal const int MaskedIdentityNumberAsterisks = 10;

    internal static JobAdRequirementQuotes? Read(
        JobAdRequirementRuleSet rules, string description, string? occupationGroupConceptId)
    {
        if (occupationGroupConceptId is null
            || OccupationGroupsWithoutPublicFilter.ConceptIds.Contains(occupationGroupConceptId))
            return null;

        var read = JobAdRequirementReader.Read(rules, description);
        var admitted = new JobAdRequirementQuotes(
            [.. read.Required.Where(quote => IsAdmitted(rules, quote, description))],
            [.. read.Merits.Where(quote => IsAdmitted(rules, quote, description))]);
        return admitted.IsEmpty ? null : admitted;
    }

    private static bool IsAdmitted(JobAdRequirementRuleSet rules, string quote, string description) =>
        description.Contains(quote, StringComparison.Ordinal)
        && !quote.Contains(RecruiterContactRedactor.Marker, StringComparison.Ordinal)
        && quote.AsSpan().Count('*') < MaskedIdentityNumberAsterisks
        && RecruiterContactRedactor.Redact(quote).Found.Count == 0
        && PersonnummerScanner.ScanWithGaps(quote).Count == 0
        && !rules.ContactLine.IsMatch(quote);
}
