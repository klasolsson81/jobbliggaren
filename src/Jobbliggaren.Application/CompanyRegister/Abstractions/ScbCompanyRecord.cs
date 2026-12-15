namespace Jobbliggaren.Application.CompanyRegister.Abstractions;

/// <summary>
/// One row yielded by <see cref="IScbCompanyRegisterSource"/> (ADR 0091): the anti-corruption boundary
/// for the SCB population channel (parity <c>JobAdImportItem</c>, ADR 0032). The SCB wire format is
/// Infrastructure-internal and never crosses into Application.
///
/// <para>
/// <b>This record is PRE-filter input.</b> The source yields every row it received, including one it
/// could not read, so that the ingest filter is the single place a row is admitted or dropped and
/// every drop is counted. A record is therefore not yet known to be a legal entity: the filter decides
/// that from <see cref="OrganizationNumber"/>, <see cref="LegalFormCode"/> and
/// <see cref="HasNaturalPersonIdentity"/> before anything is persisted.
/// </para>
/// </summary>
/// <param name="OrganizationNumber">SCB <c>orgNr</c>, trimmed and otherwise as sent; empty when the
/// row carried none. Validated by the filter, never here.</param>
/// <param name="Name">SCB <c>namn</c>, trimmed; empty when the row carried none.</param>
/// <param name="SeatMunicipalityCode">SCB <c>kommunSate</c>, the registered-seat municipality code.</param>
/// <param name="SeatMunicipalityName">The municipality's name from SCB's municipality code table,
/// or null when the table has no entry for the code.</param>
/// <param name="SniCodes">Up to five SNI codes from SCB <c>naringsgrenar</c>, ordered by SCB's
/// <c>rangordning</c>, so the first is the primary code. May be empty.</param>
/// <param name="HasAdvertisingBlock">True when any of SCB's three block fields (post, e-mail,
/// telephone) says the entity has opted out of marketing, or carries a code this build does not
/// know.</param>
/// <param name="RawStatusCode">SCB <c>ftgStat</c> as sent ("0" never active, "1" active, "9" not
/// active).</param>
/// <param name="LegalFormCode">SCB <c>jurform</c> as the row states it.</param>
/// <param name="HasNaturalPersonIdentity">True unless the row's <c>peOrgNr</c> has the form a legal
/// entity's has (it starts with 16, where a natural person's starts with the century of birth). A
/// row with no <c>peOrgNr</c> is true.</param>
public sealed record ScbCompanyRecord(
    string OrganizationNumber,
    string Name,
    string SeatMunicipalityCode,
    string? SeatMunicipalityName,
    IReadOnlyList<string> SniCodes,
    bool HasAdvertisingBlock,
    string RawStatusCode,
    string LegalFormCode,
    bool HasNaturalPersonIdentity)
{
    /// <summary>
    /// REDACTED (#883). A record's compiler-generated <c>ToString()</c> prints every public member, so
    /// a plain <c>{X}</c> MEL placeholder would write <see cref="OrganizationNumber"/> and
    /// <see cref="Name"/> into the log. Before the filter has run, the org.nr may be a personnummer
    /// and the name a person's name, so neither is printed. Pinned by
    /// <c>OrgNrRecordLoggingGuardTests</c>.
    /// </summary>
    public override string ToString() =>
        $"ScbCompanyRecord(legal form {LegalFormCode}, name and org.nr redacted)";
}
