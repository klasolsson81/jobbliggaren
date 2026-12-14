using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Jobbliggaren.Infrastructure.CompanyRegister.Scb;

/// <summary>How one SCB call ended, as the traversal needs to tell the cases apart.</summary>
internal enum ScbCallStatus
{
    /// <summary>A success status and a body of the documented shape.</summary>
    Ok,

    /// <summary>A non-success status other than the three that stop the run.</summary>
    Rejected,

    /// <summary>401, 403 or 429. The run makes no further call.</summary>
    Stopped,

    /// <summary>A success status whose body was too large or did not parse.</summary>
    Drift,
}

internal readonly record struct ScbCallResult<T>(ScbCallStatus Status, T? Value, int StatusCode)
    where T : class;

/// <summary>
/// The SCB population client: <see cref="IScbCompanyRegisterSource"/> over SCB's API-key API
/// (<c>apiafr.scb.se</c>). Every call is a GET. The key travels in one request header, set on the
/// typed <c>HttpClient</c> in <c>AddScbCompanyRegister</c> together with the process-wide rate
/// limiter; this class issues one awaited call at a time.
///
/// <para>
/// <b>What a run does.</b> It reads SCB's dataset date, the legal-form and municipality code tables,
/// and SCB's own count for every legal form and for the register as a whole. It then walks each
/// legal form outside <see cref="ScbExcludedLegalForms"/> page by page, and reads the dataset date
/// again. The traversal set comes from SCB's live code table, so a legal form SCB adds is fetched
/// without a code change.
/// </para>
///
/// <para>
/// <b>What it never requests.</b> A row-bearing path for an excluded legal form or for the
/// unfiltered register. <see cref="ScbAfrPaths"/> has no builder for one.
/// </para>
///
/// <para>
/// <b>What stops the deregister sweep.</b> Every condition below latches the run on
/// <see cref="ScbSyncOutcome"/>: a call SCB rejects, a body that is too large or does not have the
/// documented shape, a legal form whose received rows differ from SCB's count, the legal forms'
/// counts not summing to the register's, a row for another legal form than the one requested, a row
/// with no org.nr or name, and a dataset date that changed during the run. A 401, 403 or 429 also
/// ends the run on the spot. A transport failure is not handled here: it throws, and the job fails.
/// </para>
///
/// <para>
/// <b>Logging.</b> Status codes, legal form codes and national totals. Never a row, an org.nr, a
/// name, the key, a cursor value, or the text of a parse error.
/// </para>
/// </summary>
internal sealed partial class ScbCompanyRegisterClient(
    HttpClient httpClient,
    IOptions<ScbRegisterOptions> options,
    ILogger<ScbCompanyRegisterClient> logger) : IScbCompanyRegisterSource
{
    /// <summary>The request header SCB reads the key from. The key appears nowhere else in a
    /// request.</summary>
    internal const string ApiKeyHeaderName = "X-API-Key";

    // Byte caps per response kind. A body over its cap is never parsed and counts as drift. The
    // small cap is what keeps a misrouted page of rows from ever being buffered through a count
    // path.
    internal const int MaxSmallResponseBytes = 4 * 1024;
    internal const int MaxCodeTableBytes = 256 * 1024;
    internal const int MaxPageBytes = 32 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new();

    public async IAsyncEnumerable<IReadOnlyList<ScbCompanyRecord>> StreamLegalEntitiesAsync(
        ScbSyncOutcome outcome,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outcome);

        var plan = await PlanRunAsync(outcome, cancellationToken).ConfigureAwait(false);
        if (plan is null)
            yield break;

        var limit = options.Value.PageLimit;

        foreach (var (form, count) in plan.Forms)
        {
            var code = form.Code.Value;
            if (count == 0)
            {
                outcome.RecordLegalFormTraversed(code);
                continue;
            }

            // A form of `count` rows needs count/limit pages, rounded up. Two more is slack for a
            // register that grew by a page between the count and the walk; past that the paging is
            // not ending, and the walk stops instead of following it.
            var maxPages = (count / limit) + 2;
            var pages = 0;
            var rowsReceived = 0;
            int? cursor = null;
            var completed = false;

            while (true)
            {
                var call = await GetAsync<ScbAfrLegalEntityPage>(
                    ScbAfrPaths.LegalFormPage(form, limit, cursor), MaxPageBytes,
                    ScbCallKind.Page, code, cancellationToken).ConfigureAwait(false);

                if (call.Status == ScbCallStatus.Stopped)
                {
                    outcome.RecordStoppedByStatus(call.StatusCode);
                    yield break;
                }

                if (call.Status != ScbCallStatus.Ok || !IsWellFormed(call.Value!, cursor))
                {
                    if (call.Status == ScbCallStatus.Ok)
                        LogDrift(logger, ScbCallKind.Page, code, "pagination");
                    outcome.RecordLegalFormFailed();
                    break;
                }

                var page = call.Value!;
                pages++;
                rowsReceived += page.Jes!.Count;
                outcome.RecordPageFetched(code, page.Jes.Count);

                var batch = MapPage(page.Jes, code, plan.MunicipalityNames, outcome);
                if (batch.Count > 0)
                    yield return batch;

                if (page.Pagination!.HasMore == false)
                {
                    completed = true;
                    break;
                }

                if (pages >= maxPages)
                {
                    LogDrift(logger, ScbCallKind.Page, code, "more pages than the count allows");
                    outcome.RecordLegalFormFailed();
                    break;
                }

                cursor = page.Pagination.NextCursorId;
            }

            if (completed && !outcome.RecordLegalFormTraversed(code))
                LogReconciliationGap(logger, code, count, rowsReceived);
        }

        await VerifyDatasetUnchangedAsync(plan.DatasetDate, outcome, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Everything the walk needs before its first page: the dataset date, both code tables and every
    /// count. Returns null, with the outcome latched, when any of it could not be read: a run that
    /// cannot bound the register fetches nothing.
    /// </summary>
    private async Task<ScbRunPlan?> PlanRunAsync(ScbSyncOutcome outcome, CancellationToken cancellationToken)
    {
        var info = await GetAsync<ScbAfrApiInfo>(
            ScbAfrPaths.ApiInfo, MaxSmallResponseBytes, ScbCallKind.ApiInfo, null, cancellationToken)
            .ConfigureAwait(false);
        if (!Accept(info, outcome))
            return null;
        if (string.IsNullOrWhiteSpace(info.Value!.SenasteUppdateringsDatum))
            return Drift(outcome, ScbCallKind.ApiInfo, "no dataset date");

        var legalFormTable = await GetAsync<List<ScbAfrCodeRow?>>(
            ScbAfrPaths.LegalFormCodes, MaxCodeTableBytes, ScbCallKind.LegalFormCodes, null, cancellationToken)
            .ConfigureAwait(false);
        if (!Accept(legalFormTable, outcome))
            return null;

        var codes = new List<ScbLegalFormCode>(legalFormTable.Value!.Count);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in legalFormTable.Value)
        {
            // One unreadable code is enough: the walk can no longer claim to cover the register.
            if (!ScbLegalFormCode.TryCreate(row?.Kod, out var code))
                return Drift(outcome, ScbCallKind.LegalFormCodes, "a code that is not digits");
            if (seen.Add(code!.Value))
                codes.Add(code);
        }

        if (codes.Count == 0)
            return Drift(outcome, ScbCallKind.LegalFormCodes, "empty table");

        var municipalityTable = await GetAsync<List<ScbAfrCodeRow?>>(
            ScbAfrPaths.MunicipalityCodes, MaxCodeTableBytes, ScbCallKind.MunicipalityCodes, null, cancellationToken)
            .ConfigureAwait(false);
        if (!Accept(municipalityTable, outcome))
            return null;

        var municipalityNames = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var row in municipalityTable.Value!)
        {
            var code = row?.Kod?.Trim();
            var name = row?.Klartext?.Trim();
            if (!string.IsNullOrEmpty(code) && !string.IsNullOrEmpty(name))
                municipalityNames[code] = name;
        }

        if (municipalityNames.Count == 0)
            return Drift(outcome, ScbCallKind.MunicipalityCodes, "empty table");

        // SCB's count for EVERY legal form, the excluded ones included: the sum is what proves the
        // code table partitions the register, and so that a walk over the table covers it.
        var forms = new List<(ScbTraversedLegalForm Form, int Count)>(codes.Count);
        long sum = 0;
        foreach (var code in codes)
        {
            var counted = await GetAsync<ScbAfrCount>(
                ScbAfrPaths.LegalFormCount(code), MaxSmallResponseBytes,
                ScbCallKind.LegalFormCount, code.Value, cancellationToken).ConfigureAwait(false);
            if (!Accept(counted, outcome))
                return null;
            if (counted.Value!.Count is not { } count || count < 0)
                return Drift(outcome, ScbCallKind.LegalFormCount, "no count", code.Value);

            outcome.RecordLegalFormCounted(code.Value, count);
            sum += count;
            if (ScbTraversedLegalForm.TryCreate(code, out var form))
                forms.Add((form!, count));
        }

        var register = await GetAsync<ScbAfrCount>(
            ScbAfrPaths.RegisterCount, MaxSmallResponseBytes, ScbCallKind.RegisterCount, null, cancellationToken)
            .ConfigureAwait(false);
        if (!Accept(register, outcome))
            return null;
        if (register.Value!.Count is not { } total || total < 0)
            return Drift(outcome, ScbCallKind.RegisterCount, "no count");

        if (sum != total)
        {
            // Some entity has a legal form the code table does not list, so no walk over the table
            // sees it. The rows that are reachable are still fetched; the sweep is not run.
            LogCoverageMismatch(logger, codes.Count, sum, total);
            outcome.MarkTruncatedOrErrored();
        }

        LogPlanned(logger, codes.Count, forms.Count, total, info.Value.SenasteUppdateringsDatum!);
        return new ScbRunPlan(info.Value.SenasteUppdateringsDatum!, municipalityNames, forms);
    }

    private async Task VerifyDatasetUnchangedAsync(
        string datasetDateAtStart, ScbSyncOutcome outcome, CancellationToken cancellationToken)
    {
        var info = await GetAsync<ScbAfrApiInfo>(
            ScbAfrPaths.ApiInfo, MaxSmallResponseBytes, ScbCallKind.ApiInfo, null, cancellationToken)
            .ConfigureAwait(false);
        if (!Accept(info, outcome))
            return;

        var datasetDateAtEnd = info.Value!.SenasteUppdateringsDatum;
        if (string.Equals(datasetDateAtStart, datasetDateAtEnd, StringComparison.Ordinal))
            return;

        // SCB replaced the dataset while it was being walked: the pages come from two versions.
        LogDatasetChanged(logger, datasetDateAtStart, Bounded(datasetDateAtEnd));
        outcome.MarkTruncatedOrErrored();
    }

    /// <summary>True for a usable answer. Otherwise records on the outcome why the run cannot go
    /// on.</summary>
    private static bool Accept<T>(ScbCallResult<T> call, ScbSyncOutcome outcome) where T : class
    {
        switch (call.Status)
        {
            case ScbCallStatus.Ok:
                return true;
            case ScbCallStatus.Stopped:
                outcome.RecordStoppedByStatus(call.StatusCode);
                return false;
            default:
                outcome.MarkTruncatedOrErrored();
                return false;
        }
    }

    private ScbRunPlan? Drift(ScbSyncOutcome outcome, ScbCallKind kind, string cause, string? legalFormCode = null)
    {
        LogDrift(logger, kind, legalFormCode, cause);
        outcome.MarkTruncatedOrErrored();
        return null;
    }

    /// <summary>
    /// True when the page can be acted on: it has a row list and says whether more follows, and a
    /// page that says more follows names a cursor that moves the walk forward.
    /// </summary>
    internal static bool IsWellFormed(ScbAfrLegalEntityPage page, int? currentCursor)
    {
        if (page.Jes is null || page.Pagination?.HasMore is not { } hasMore)
            return false;
        if (!hasMore)
            return true;

        return page.Jes.Count > 0
            && page.Pagination.NextCursorId is { } next
            && next != currentCursor;
    }

    private static List<ScbCompanyRecord> MapPage(
        IReadOnlyList<ScbAfrLegalEntityRow?> rows, string requestedLegalForm,
        IReadOnlyDictionary<string, string> municipalityNames, ScbSyncOutcome outcome)
    {
        var batch = new List<ScbCompanyRecord>(rows.Count);
        foreach (var row in rows)
        {
            var record = ScbLegalEntityRowMapper.Map(row, municipalityNames);

            // A row of another legal form than the one asked for may be of an excluded one. It
            // goes no further than this line.
            if (row is not null && !string.Equals(record.LegalFormCode, requestedLegalForm, StringComparison.Ordinal))
            {
                outcome.RecordMisroutedRow();
                continue;
            }

            if (record.OrganizationNumber.Length == 0 || record.Name.Length == 0)
                outcome.RecordUnreadableRow();

            batch.Add(record);
        }

        return batch;
    }

    private async Task<ScbCallResult<T>> GetAsync<T>(
        string path, int maxBytes, ScbCallKind kind, string? legalFormCode, CancellationToken cancellationToken)
        where T : class
    {
        // One deadline for the whole call. HttpClient.Timeout ends when the headers arrive, and the
        // body is read after that, so without this a stalled body would hold the run indefinitely.
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromMinutes(options.Value.HttpTimeoutMinutes));

        try
        {
            using var response = await httpClient
                .GetAsync(path, HttpCompletionOption.ResponseHeadersRead, deadline.Token)
                .ConfigureAwait(false);
            var statusCode = (int)response.StatusCode;

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                or HttpStatusCode.TooManyRequests)
            {
                // Status only. A 401 or 403 answers the key, and its body may repeat what was sent.
                LogStopped(logger, kind, legalFormCode, statusCode, RetryAfterSeconds(response));
                return new ScbCallResult<T>(ScbCallStatus.Stopped, null, statusCode);
            }

            if (!response.IsSuccessStatusCode)
            {
                LogRejected(logger, kind, legalFormCode, statusCode,
                    await ReadReasonAsync(response, options.Value.ApiKey, deadline.Token).ConfigureAwait(false));
                return new ScbCallResult<T>(ScbCallStatus.Rejected, null, statusCode);
            }

            try
            {
                await using var body = new ScbCappedReadStream(
                    await response.Content.ReadAsStreamAsync(deadline.Token).ConfigureAwait(false), maxBytes);
                var value = await JsonSerializer
                    .DeserializeAsync<T>(body, JsonOptions, deadline.Token).ConfigureAwait(false);
                if (value is not null)
                    return new ScbCallResult<T>(ScbCallStatus.Ok, value, statusCode);

                LogDrift(logger, kind, legalFormCode, "null body");
            }
            catch (Exception ex) when (ex is JsonException or ScbResponseTooLargeException)
            {
                // The type only. A JsonException's message can quote the document it failed on.
                LogDrift(logger, kind, legalFormCode, ex.GetType().Name);
            }

            return new ScbCallResult<T>(ScbCallStatus.Drift, null, statusCode);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new TimeoutException(
                $"SCB did not complete a {kind} call within {options.Value.HttpTimeoutMinutes} minutes.");
        }
    }

    // The header is delta-seconds in SCB's contract. Only a parsed, bounded number is ever logged.
    private static int? RetryAfterSeconds(HttpResponseMessage response) =>
        response.StatusCode == HttpStatusCode.TooManyRequests
        && response.Headers.RetryAfter?.Delta is { } delta
        && delta >= TimeSpan.Zero && delta <= TimeSpan.FromDays(1)
            ? (int)delta.TotalSeconds
            : null;

    private const int MaxLoggedValueLength = 64;

    private static string Bounded(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return "(none)";
        var cleaned = new string([.. value.Take(MaxLoggedValueLength).Select(ch => char.IsControl(ch) ? ' ' : ch)]);
        return value.Length > MaxLoggedValueLength ? cleaned + "…" : cleaned;
    }

    private const int MaxReasonLength = 500;

    // The raw error body is never materialised past this. Comfortably above MaxReasonLength even
    // for multi-byte UTF-8.
    private const int MaxReasonBytes = 2048;

    internal const string RedactedKey = "[key redacted]";

    /// <summary>
    /// Reads a bounded, single-lined slice of a non-success body: SCB's problem document says why a
    /// request was refused. A refusal carries no register rows, since the request was refused. If
    /// the body repeats the key, the key is cut out before anything is clipped or returned, and so
    /// is a leading part of it that the byte cap left at the end. Never throws: a reason must not
    /// turn a handled failure into a crash.
    /// </summary>
    internal static async Task<string> ReadReasonAsync(
        HttpResponseMessage response, string? apiKey, CancellationToken cancellationToken)
    {
        try
        {
            // At most MaxReasonBytes + 1: the extra byte is the truncation probe.
            await using var stream = await response.Content
                .ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            var raw = new byte[MaxReasonBytes + 1];
            var read = 0;
            int n;
            while (read < raw.Length
                && (n = await stream.ReadAsync(raw.AsMemory(read), cancellationToken).ConfigureAwait(false)) > 0)
            {
                read += n;
            }

            var clipped = read > MaxReasonBytes;
            var body = ScrubKey(Encoding.UTF8.GetString(raw, 0, Math.Min(read, MaxReasonBytes)), apiKey, clipped);

            var buffer = new StringBuilder(Math.Min(body.Length, MaxReasonLength));
            foreach (var ch in body)
            {
                if (buffer.Length >= MaxReasonLength)
                {
                    clipped = true;
                    break;
                }

                // Anything a log viewer could render as a line break: control characters and the
                // Unicode line and paragraph separators, which char.IsControl misses.
                var breaksLine = char.IsControl(ch) || ch is '\u2028' or '\u2029';
                buffer.Append(breaksLine ? ' ' : ch);
            }

            var reason = buffer.ToString().Trim();
            if (reason.Length == 0)
                return "(empty body)";
            return clipped ? reason + "…" : reason;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return $"(body unreadable: {ex.GetType().Name})";
        }
    }

    private static string ScrubKey(string body, string? apiKey, bool cutByByteCap)
    {
        var key = apiKey?.Trim();
        if (string.IsNullOrEmpty(key))
            return body;

        var scrubbed = body.Replace(key, RedactedKey, StringComparison.Ordinal);
        if (!cutByByteCap)
            return scrubbed;

        // The cap may have cut the body in the middle of the key. Drop the longest tail that is a
        // leading part of it.
        for (var length = Math.Min(key.Length - 1, scrubbed.Length); length > 0; length--)
        {
            if (scrubbed.EndsWith(key[..length], StringComparison.Ordinal))
                return scrubbed[..^length];
        }

        return scrubbed;
    }

    private sealed record ScbRunPlan(
        string DatasetDate,
        IReadOnlyDictionary<string, string> MunicipalityNames,
        IReadOnlyList<(ScbTraversedLegalForm Form, int Count)> Forms);

    [LoggerMessage(EventId = 5720, Level = LogLevel.Information,
        Message = "ScbCompanyRegisterClient: {LegalForms} legal forms counted, {Traversed} to walk, register total {RegisterTotal}, dataset date {DatasetDate}.")]
    private static partial void LogPlanned(
        ILogger logger, int legalForms, int traversed, int registerTotal, string datasetDate);

    [LoggerMessage(EventId = 5721, Level = LogLevel.Warning,
        Message = "ScbCompanyRegisterClient: SCB answered {StatusCode} to a {Kind} call (legal form {LegalForm}): {Reason}. The deregister sweep will not run.")]
    private static partial void LogRejected(
        ILogger logger, ScbCallKind kind, string? legalForm, int statusCode, string reason);

    [LoggerMessage(EventId = 5722, Level = LogLevel.Error,
        Message = "ScbCompanyRegisterClient: SCB answered {StatusCode} to a {Kind} call (legal form {LegalForm}, Retry-After {RetryAfterSeconds} s). The run stops here and makes no further call.")]
    private static partial void LogStopped(
        ILogger logger, ScbCallKind kind, string? legalForm, int statusCode, int? retryAfterSeconds);

    [LoggerMessage(EventId = 5723, Level = LogLevel.Warning,
        Message = "ScbCompanyRegisterClient: a {Kind} answer (legal form {LegalForm}) is not what this build reads: {Cause}. The deregister sweep will not run.")]
    private static partial void LogDrift(ILogger logger, ScbCallKind kind, string? legalForm, string cause);

    [LoggerMessage(EventId = 5724, Level = LogLevel.Warning,
        Message = "ScbCompanyRegisterClient: the {LegalForms} legal forms count {Sum} entities, the register {RegisterTotal}. Some entity has a legal form the code table does not list. The deregister sweep will not run.")]
    private static partial void LogCoverageMismatch(ILogger logger, int legalForms, long sum, int registerTotal);

    [LoggerMessage(EventId = 5725, Level = LogLevel.Warning,
        Message = "ScbCompanyRegisterClient: legal form {LegalForm} was counted at {Count} and returned {Rows} rows. The deregister sweep will not run.")]
    private static partial void LogReconciliationGap(ILogger logger, string legalForm, int count, int rows);

    [LoggerMessage(EventId = 5726, Level = LogLevel.Warning,
        Message = "ScbCompanyRegisterClient: SCB's dataset date was {AtStart} when the run began and {AtEnd} when it ended. The deregister sweep will not run.")]
    private static partial void LogDatasetChanged(ILogger logger, string atStart, string atEnd);
}

/// <summary>What a call was for. Logged in place of its path, which for a page carries a cursor.</summary>
internal enum ScbCallKind
{
    ApiInfo,
    LegalFormCodes,
    MunicipalityCodes,
    LegalFormCount,
    RegisterCount,
    Page,
}

internal sealed class ScbResponseTooLargeException() : Exception("The SCB response exceeded its byte cap.");

/// <summary>
/// A read-only view of a response body that refuses to yield more than a fixed number of bytes. It
/// throws on the read that would pass the cap, so a larger body is never parsed.
/// </summary>
internal sealed class ScbCappedReadStream(Stream inner, long maxBytes) : Stream
{
    private long _read;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position
    {
        get => _read;
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) =>
        Account(inner.Read(buffer, offset, count));

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
        Account(await inner.ReadAsync(buffer, cancellationToken).ConfigureAwait(false));

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    private int Account(int bytes)
    {
        _read += bytes;
        return _read > maxBytes ? throw new ScbResponseTooLargeException() : bytes;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
            inner.Dispose();
        base.Dispose(disposing);
    }

    public override async ValueTask DisposeAsync()
    {
        await inner.DisposeAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }
}
