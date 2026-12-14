using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Domain.CompanyWatches;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>Result of filtering one fetched SCB batch into persistable legal-entity rows.</summary>
/// <param name="Entries">The rows that passed every guard, mapped to the read-model.</param>
/// <param name="ExcludedPersonnummerShaped">Rows dropped because the org.nr is
/// personnummer-shaped.</param>
/// <param name="ExcludedInvalid">Rows dropped because the org.nr failed 10-digit validation or the
/// row carried no name.</param>
/// <param name="ExcludedLegalForm">Rows dropped because their own legal form is in
/// <see cref="ScbExcludedLegalForms"/>.</param>
/// <param name="ExcludedNaturalPersonIdentity">Rows dropped because their <c>peOrgNr</c> is a
/// natural person's.</param>
internal readonly record struct ScbFilterResult(
    IReadOnlyList<ScbCompanyRegisterEntry> Entries,
    int ExcludedPersonnummerShaped,
    int ExcludedInvalid,
    int ExcludedLegalForm,
    int ExcludedNaturalPersonIdentity)
{
    /// <summary>Every row this batch lost to a guard, whatever the cause.</summary>
    public int ExcludedTotal =>
        ExcludedPersonnummerShaped + ExcludedInvalid + ExcludedLegalForm + ExcludedNaturalPersonIdentity;
}

/// <summary>
/// The register's legal-entities-only ingest guard (ADR 0091 D11 and D12(3)), a PURE function so the
/// GDPR-critical exclusion is unit-testable without a DB, HTTP or DI. Every row the source yields
/// passes through here, from every page, and nothing reaches <c>company_register</c> any other way.
/// It stays here: it is never moved into the client or the mapper, where a row could be dropped
/// before it was counted.
///
/// <para>Per row, in this order, each drop under its own counter:</para>
/// <list type="number">
/// <item>the org.nr fails 10-digit validation;</item>
/// <item>the org.nr is personnummer-shaped
/// (<see cref="OrganizationNumber.IsPersonnummerShaped"/>);</item>
/// <item>the row has no name;</item>
/// <item>the row's own legal form is in <see cref="ScbExcludedLegalForms"/>;</item>
/// <item>the row's <c>peOrgNr</c> is a natural person's.</item>
/// </list>
///
/// <para>
/// The first two are the guards the register has had since ADR 0091 and they run first, so their
/// counters mean what they always have. They read the number itself, whatever SCB says the row is.
/// The last two read what SCB says the row is, and so catch what the number cannot show: an estate
/// whose org.nr is not personnummer-shaped.
/// </para>
/// </summary>
internal static class ScbLegalEntityFilter
{
    public static ScbFilterResult Apply(IReadOnlyList<ScbCompanyRecord> batch)
    {
        ArgumentNullException.ThrowIfNull(batch);

        var entries = new List<ScbCompanyRegisterEntry>(batch.Count);
        var excludedPersonnummerShaped = 0;
        var excludedInvalid = 0;
        var excludedLegalForm = 0;
        var excludedNaturalPersonIdentity = 0;

        foreach (var record in batch)
        {
            var orgNr = OrganizationNumber.Create(record.OrganizationNumber);
            if (orgNr.IsFailure)
            {
                excludedInvalid++;
                continue;
            }

            if (orgNr.Value.IsPersonnummerShaped())
            {
                excludedPersonnummerShaped++;
                continue;
            }

            if (string.IsNullOrWhiteSpace(record.Name))
            {
                excludedInvalid++;
                continue;
            }

            if (ScbExcludedLegalForms.Contains(record.LegalFormCode))
            {
                excludedLegalForm++;
                continue;
            }

            if (record.HasNaturalPersonIdentity)
            {
                excludedNaturalPersonIdentity++;
                continue;
            }

            entries.Add(MapEntry(record));
        }

        return new ScbFilterResult(
            entries, excludedPersonnummerShaped, excludedInvalid, excludedLegalForm,
            excludedNaturalPersonIdentity);
    }

    private static ScbCompanyRegisterEntry MapEntry(ScbCompanyRecord record) => new()
    {
        OrganizationNumber = record.OrganizationNumber,
        Name = record.Name,
        SeatMunicipalityCode = record.SeatMunicipalityCode,
        SeatMunicipalityName = record.SeatMunicipalityName,
        SniCodes = [.. record.SniCodes],
        HasAdvertisingBlock = record.HasAdvertisingBlock,
        ScbStatusRaw = string.IsNullOrWhiteSpace(record.RawStatusCode) ? null : record.RawStatusCode,
        Status = MapStatus(record.RawStatusCode),
    };

    // SCB ftgStat: "1" = active; "0" (never active), "9" (no longer active) and anything unexpected →
    // Deregistered. The raw value is preserved in scb_status_raw.
    internal static CompanyRegisterStatus MapStatus(string? rawStatus) =>
        string.Equals(rawStatus, "1", StringComparison.Ordinal)
            ? CompanyRegisterStatus.Active
            : CompanyRegisterStatus.Deregistered;
}
