using System.Collections.Frozen;

namespace Jobbliggaren.Application.JobAds.Abstractions;

/// <summary>
/// Occupation names that say a role and no trade, which JobTech files under one trade all the same.
/// "Teamledare" is filed under Försäljnings- och marknadschefer, so a team leader in a factory was proposed
/// as a sales manager (#2369). Klas decided on 2026-12-23 that such a name, on its own, proposes nothing.
///
/// <para>Only what is read from text: <see cref="IOccupationSearcher"/> still finds the name for a user who
/// looks for it. A proposal stored by an earlier import cites the name, so the reads leave it out too.</para>
/// </summary>
public static class RoleNamesWithoutATrade
{
    internal static FrozenSet<string> Names { get; } =
        FrozenSet.Create(StringComparer.OrdinalIgnoreCase, "Teamledare");

    public static bool Contains(string occupationName) => Names.Contains(occupationName);
}
