using System.Collections.Frozen;
using Jobbliggaren.Application.CompanyRegister.Abstractions;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Scb;

/// <summary>
/// The codes in SCB's three block fields that mean the entity accepts contact. Every other value,
/// a missing one included, is read as a block: a code SCB adds later must not open an entity that
/// has opted out. Each set belongs to one of SCB's code tables (<c>reklamsparrtypkoder</c>,
/// <c>telefonsparrtypkoder</c>, <c>epostsparrtypkoder</c>), and <c>ScbRecordedAnswersTests</c> holds
/// each against the table as SCB answered it.
/// </summary>
internal static class ScbAdvertisingBlockCodes
{
    public static readonly FrozenSet<int> AcceptsPost = FrozenSet.ToFrozenSet([1]);
    public static readonly FrozenSet<int> AcceptsTelephone = FrozenSet.ToFrozenSet([1]);
    public static readonly FrozenSet<int> AcceptsEmail = FrozenSet.ToFrozenSet([1]);

    public static bool IsBlocked(int? post, int? telephone, int? email) =>
        !Accepts(AcceptsPost, post) || !Accepts(AcceptsTelephone, telephone) || !Accepts(AcceptsEmail, email);

    private static bool Accepts(FrozenSet<int> accepting, int? code) =>
        code is { } value && accepting.Contains(value);
}

/// <summary>
/// Maps one SCB row to the neutral <see cref="ScbCompanyRecord"/>. Pure, and it maps EVERY row: a
/// row it cannot read becomes a record with an empty org.nr or name, which
/// <see cref="ScbLegalEntityFilter"/> then drops and counts. Nothing is dropped here, so no row
/// leaves the run uncounted.
/// </summary>
internal static class ScbLegalEntityRowMapper
{
    internal const int MaxSniCodes = 5;

    // SCB's peOrgNr is twelve digits. A legal entity's starts with 16; a natural person's starts
    // with the century of birth.
    private const string LegalEntityIdentityPrefix = "16";

    public static ScbCompanyRecord Map(
        ScbAfrLegalEntityRow? row, IReadOnlyDictionary<string, string> municipalityNames)
    {
        ArgumentNullException.ThrowIfNull(municipalityNames);

        var municipalityCode = row?.KommunSate?.Trim() ?? string.Empty;

        return new ScbCompanyRecord(
            OrganizationNumber: row?.OrgNr?.Trim() ?? string.Empty,
            Name: row?.Namn?.Trim() ?? string.Empty,
            SeatMunicipalityCode: municipalityCode,
            SeatMunicipalityName: municipalityNames.GetValueOrDefault(municipalityCode),
            SniCodes: MapSniCodes(row?.Naringsgrenar),
            HasAdvertisingBlock: ScbAdvertisingBlockCodes.IsBlocked(
                row?.ReklamSparrTyp, row?.TelefonSparrTyp, row?.EpostSparrTyp),
            RawStatusCode: row?.FtgStat?.Trim() ?? string.Empty,
            LegalFormCode: row?.Jurform?.Trim() ?? string.Empty,
            HasNaturalPersonIdentity: !IsLegalEntityIdentity(row?.PeOrgNr));
    }

    // Anything that is not the legal-entity form counts as a natural person's, a missing value
    // included: the guard that reads it must fail closed.
    private static bool IsLegalEntityIdentity(string? peOrgNr) =>
        peOrgNr is not null && peOrgNr.Trim().StartsWith(LegalEntityIdentityPrefix, StringComparison.Ordinal);

    private static IReadOnlyList<string> MapSniCodes(IReadOnlyList<ScbAfrIndustry?>? industries)
    {
        if (industries is null || industries.Count == 0)
            return [];

        // OrderBy is stable, so entries SCB gave no rank keep the order they were sent in, last.
        return [.. industries
            .Where(industry => !string.IsNullOrWhiteSpace(industry?.Naringsgren))
            .OrderBy(industry => industry!.Rangordning ?? int.MaxValue)
            .Select(industry => industry!.Naringsgren!.Trim())
            .Distinct(StringComparer.Ordinal)
            .Take(MaxSniCodes)];
    }
}
