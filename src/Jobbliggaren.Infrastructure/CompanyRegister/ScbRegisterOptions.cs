using System.ComponentModel.DataAnnotations;

namespace Jobbliggaren.Infrastructure.CompanyRegister;

/// <summary>
/// Configuration for the SCB company-register population channel (ADR 0091), bound from the
/// <c>ScbRegister</c> section and validated on start. Ships <see cref="Enabled"/>=false, so CI and any
/// environment without the SCB key stay dark and the recurring job no-ops.
/// </summary>
public sealed class ScbRegisterOptions
{
    public const string SectionName = "ScbRegister";

    /// <summary>The only host the key is ever sent to. <see cref="BaseUrl"/> is refused at
    /// registration unless it is <c>https</c> on exactly this host.</summary>
    public const string ApiHost = "apiafr.scb.se";

    /// <summary>Master switch. When false the refresh job runs but does nothing (no SCB call, no key
    /// read). Default false.</summary>
    public bool Enabled { get; set; }

    /// <summary>
    /// SCB's API key, sent in the <c>X-API-Key</c> header. Required when <see cref="Enabled"/> is true.
    /// It is personal to the account holder and may not be shared: it lives in a file outside every
    /// checkout that <c>ScbRegister__ApiKey_FILE</c> points at. Never committed, never logged.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>SCB API base URL, version segment included. This default is its only home: no
    /// appsettings file repeats it.</summary>
    [Required]
    public string BaseUrl { get; set; } = $"https://{ApiHost}/v1/";

    /// <summary>Cron for the recurring refresh job (UTC). Default weekly Saturday 06:00: SCB updates
    /// the register every night except Saturday to Sunday, and the slot is clear of the 02:00–05:00
    /// UTC database-contention window (senior-cto-advisor 2026-07-09).</summary>
    [Required]
    public string SyncCadenceCron { get; set; } = "0 6 * * 6";

    /// <summary>Rows per page, and so per upsert batch. SCB caps a page at 5 000 and asks for the
    /// same value through a whole traversal. (The call budget is NOT config: it is enforced by a
    /// static process-wide rate limiter in <c>AddScbCompanyRegister</c>.)</summary>
    [Range(1, 5000)]
    public int PageLimit { get; set; } = 5000;

    /// <summary>Absolute floor: the deregister sweep is SKIPPED unless at least this many legal-entity
    /// rows were persisted this run. Guards against a partial run, and against a run whose rows the
    /// ingest filter dropped, flipping the untouched majority to Deregistered. Default 500 000 (about
    /// half the register).</summary>
    [Range(1, int.MaxValue)]
    public int FloorAbsolute { get; set; } = 500_000;

    /// <summary>Relative floor: the sweep is SKIPPED unless this run's persisted row count is at least
    /// this ratio of the largest <c>RowsUpserted</c> in prior <c>CompanyRegisterSynced</c> audit rows.
    /// Parity the JobTech snapshot floor-guard.</summary>
    [Range(0.0, 1.0)]
    public double FloorRelativeRatio { get; set; } = 0.80;

    /// <summary>Per-call HTTP timeout in minutes. It spans every attempt of one call.</summary>
    [Range(1, 30)]
    public int HttpTimeoutMinutes { get; set; } = 5;

    /// <summary>
    /// True when <paramref name="apiKey"/> can be sent as a header value as it stands: after
    /// trimming it is 16 to 512 characters, each an ASCII letter, a digit or one of
    /// <c>. _ ~ + / = -</c>. A file that holds anything but the bare key on one line fails here, by
    /// name, before a request is built.
    /// </summary>
    public static bool IsUsableApiKey(string? apiKey)
    {
        var trimmed = apiKey?.Trim();
        return trimmed is { Length: >= 16 and <= 512 }
            && trimmed.All(static ch => char.IsAsciiLetterOrDigit(ch) || "._~+/=-".Contains(ch, StringComparison.Ordinal));
    }

    /// <summary>
    /// True when <paramref name="baseUrl"/> is an absolute <c>https</c> URL on exactly
    /// <see cref="ApiHost"/>, default port, ending in a slash. Anything else would send a personal
    /// key wherever a mistyped setting points.
    /// </summary>
    public static bool IsAllowedBaseUrl(string? baseUrl) =>
        Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
        && uri.Scheme == Uri.UriSchemeHttps
        && string.Equals(uri.Host, ApiHost, StringComparison.Ordinal)
        && uri.IsDefaultPort
        && string.IsNullOrEmpty(uri.UserInfo)
        && string.IsNullOrEmpty(uri.Query)
        && string.IsNullOrEmpty(uri.Fragment)
        && uri.AbsolutePath.EndsWith('/');
}
