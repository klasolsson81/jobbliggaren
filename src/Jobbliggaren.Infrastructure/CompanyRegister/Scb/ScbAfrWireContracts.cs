using System.Text.Json.Serialization;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Scb;

// Wire shapes of SCB's API-key API (https://apiafr.scb.se, OpenAPI v1), Infrastructure-internal.
//
// Each type lists the fields this build reads and no others. System.Text.Json skips a member it has
// no property for, so a field that is not listed here is never materialised: a row's telephone
// number, e-mail address and postal address are read past and never held in a .NET object.
// ScbAfrWireContractTests pins the exact member set of every type, so adding one is a reviewed
// change.
//
// No schema in SCB's contract marks a field required, so every member is nullable and the client
// decides what an absent one means.

/// <summary><c>countResponseData</c>: a national total, and the path SCB counted.</summary>
internal sealed record ScbAfrCount(
    [property: JsonPropertyName("count")] int? Count,
    [property: JsonPropertyName("path")] string? Path);

/// <summary><c>apiInfoData</c>. <see cref="SenasteUppdateringsDatum"/> is compared as text between
/// the start and the end of a run and never parsed.</summary>
internal sealed record ScbAfrApiInfo(
    [property: JsonPropertyName("apiNamn")] string? ApiNamn,
    [property: JsonPropertyName("senasteUppdateringsDatum")] string? SenasteUppdateringsDatum);

/// <summary>A code-table row whose code is text (legal forms, municipalities).</summary>
internal sealed record ScbAfrCodeRow(
    [property: JsonPropertyName("kod")] string? Kod,
    [property: JsonPropertyName("klartext")] string? Klartext);

/// <summary><c>cursorPaginationResponseData</c>.</summary>
internal sealed record ScbAfrPagination(
    [property: JsonPropertyName("nextCursorId")] int? NextCursorId,
    [property: JsonPropertyName("limit")] int? Limit,
    [property: JsonPropertyName("hasMore")] bool? HasMore);

/// <summary>One page of <c>juridiskaenheter/juridiskform/{kod}/full</c>.</summary>
internal sealed record ScbAfrLegalEntityPage(
    [property: JsonPropertyName("jes")] IReadOnlyList<ScbAfrLegalEntityRow?>? Jes,
    [property: JsonPropertyName("pagination")] ScbAfrPagination? Pagination);

/// <summary>The harvested part of <c>jeFullData</c>.</summary>
internal sealed record ScbAfrLegalEntityRow(
    [property: JsonPropertyName("peOrgNr")] string? PeOrgNr,
    [property: JsonPropertyName("orgNr")] string? OrgNr,
    [property: JsonPropertyName("namn")] string? Namn,
    [property: JsonPropertyName("kommunSate")] string? KommunSate,
    [property: JsonPropertyName("ftgStat")] string? FtgStat,
    [property: JsonPropertyName("jurform")] string? Jurform,
    [property: JsonPropertyName("reklamSparrTyp")] int? ReklamSparrTyp,
    [property: JsonPropertyName("telefonSparrTyp")] int? TelefonSparrTyp,
    [property: JsonPropertyName("epostSparrTyp")] int? EpostSparrTyp,
    [property: JsonPropertyName("naringsgrenar")] IReadOnlyList<ScbAfrIndustry?>? Naringsgrenar)
{
    /// <summary>A row's name may be a natural person's and its org.nr a personnummer, so neither is
    /// rendered.</summary>
    public override string ToString() =>
        $"ScbAfrLegalEntityRow(legal form {Jurform}, name and org.nr redacted)";
}

/// <summary>The harvested part of <c>naringsgrenData</c>.</summary>
internal sealed record ScbAfrIndustry(
    [property: JsonPropertyName("rangordning")] int? Rangordning,
    [property: JsonPropertyName("naringsgren")] string? Naringsgren);
