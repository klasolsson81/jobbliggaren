using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>One request as the SCB client sent it, kept for assertions after the response is gone.</summary>
internal sealed record ScbSentRequest(
    HttpMethod Method, Uri Uri, IReadOnlyList<KeyValuePair<string, string>> Headers)
{
    /// <summary>The path and query relative to SCB's versioned base URL.</summary>
    public string RelativePath => Uri.PathAndQuery["/v1/".Length..];
}

/// <summary>
/// Stands in for SCB at the transport seam: records every request and answers from a function of its
/// relative path. It is the primary handler, so everything the production pipeline does above it
/// (default headers, rate limiter, retry) is real.
/// </summary>
internal sealed class ScbRecordingHandler(Func<string, HttpResponseMessage> respond) : HttpMessageHandler
{
    private readonly ConcurrentQueue<ScbSentRequest> _requests = new();

    public IReadOnlyList<ScbSentRequest> Requests => [.. _requests];

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var sent = new ScbSentRequest(
            request.Method,
            request.RequestUri!,
            [.. request.Headers.SelectMany(header =>
                header.Value.Select(value => KeyValuePair.Create(header.Key, value)))]);
        _requests.Enqueue(sent);
        return Task.FromResult(respond(sent.RelativePath));
    }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    public static HttpResponseMessage Problem(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/problem+json") };
}

/// <summary>
/// Captures everything any logger writes at any level: the category, the formatted message, every
/// structured value and the exception text. A secret that reached a log by any of those routes is in
/// <see cref="Everything"/>.
/// </summary>
internal sealed class ScbCapturedLogs : ILoggerProvider
{
    private readonly ConcurrentQueue<(string Category, LogLevel Level, string Text)> _entries = new();

    public IReadOnlyList<(string Category, LogLevel Level, string Text)> Entries => [.. _entries];

    public string Everything => string.Join('\n', _entries.Select(entry => entry.Category + ' ' + entry.Text));

    public ILogger CreateLogger(string categoryName) => new Sink(categoryName, _entries);

    public void Dispose()
    {
    }

    private sealed class Sink(
        string category, ConcurrentQueue<(string Category, LogLevel Level, string Text)> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            entries.Enqueue((category, LogLevel.Trace, "scope " + Render(state)));
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            entries.Enqueue((category, logLevel,
                formatter(state, exception) + ' ' + Render(state) + ' ' + exception));
        }

        private static string Render<TState>(TState state) =>
            state is IEnumerable<KeyValuePair<string, object?>> values
                ? string.Join(' ', values.Select(pair => pair.Key + '=' + pair.Value))
                : state?.ToString() ?? string.Empty;
    }
}

/// <summary>
/// A stand-in for SCB's register API that answers the way its OpenAPI document (read 2026-12-14)
/// and its recorded answers (2026-12-15) say it answers: the same paths, the same envelopes, cursor
/// paging over a fixed row order, and a last page that still names a cursor. It
/// holds a register invented for the test, so nothing asserted through it is a fact about SCB's
/// data. What it lets a test assert is what the client does with an answer of that shape.
/// </summary>
internal sealed partial class SimulatedScb
{
    private readonly List<(string Code, string Name)> _legalForms = [];
    private readonly Dictionary<string, List<JsonObject>> _rows = new(StringComparer.Ordinal);
    private int _apiInfoCalls;

    /// <summary>What <c>api-info</c> answers on its first call.</summary>
    public string DatasetDate { get; set; } = "2026-12-12T00:00:00";

    /// <summary>What <c>api-info</c> answers on every later call. Null repeats the first.</summary>
    public string? DatasetDateAtEnd { get; set; }

    /// <summary>Added to the sum of the legal forms' counts in the register's own count.</summary>
    public int EntitiesOutsideTheCodeTable { get; set; }

    /// <summary>Added to one legal form's count without adding a row.</summary>
    public Dictionary<string, int> CountedAbove { get; } = new(StringComparer.Ordinal);

    /// <summary>Answers a path before the simulation does. Null lets the simulation answer.</summary>
    public Func<string, HttpResponseMessage?>? Override { get; set; }

    public SimulatedScb WithLegalForm(string code, string name, params JsonObject[] rows)
    {
        _legalForms.Add((code, name));
        _rows[code] = [.. rows];
        return this;
    }

    /// <summary>A row of <c>jeFullData</c> carrying the fields the client reads and the contact
    /// fields it does not.</summary>
    public static JsonObject Row(
        string orgNr, string legalForm, string name = "Exempelbolaget AB", string municipality = "0180",
        string status = "1", int? post = 1, int? telephone = 1, int? email = 1,
        params (int Rank, string Code)[] industries) => new()
        {
            ["peOrgNr"] = "16" + orgNr,
            ["orgNr"] = orgNr,
            ["namn"] = name,
            ["postAdress"] = new JsonObject { ["postNr"] = "11122", ["postOrt"] = "Exempelstad" },
            ["kommunSate"] = municipality,
            ["ftgStat"] = status,
            ["jurform"] = legalForm,
            ["reklamSparrTyp"] = post,
            ["telefonSparrTyp"] = telephone,
            ["epostSparrTyp"] = email,
            ["tel"] = "0101234567",
            ["epost"] = "info@example.se",
            ["naringsgrenar"] = new JsonArray([.. industries.Select(industry => (JsonNode)new JsonObject
            {
                ["rangordning"] = industry.Rank,
                ["naringsgren"] = industry.Code,
            })]),
        };

    public HttpResponseMessage Respond(string path)
    {
        if (Override?.Invoke(path) is { } overridden)
            return overridden;

        switch (path)
        {
            case "api-info":
                var date = _apiInfoCalls++ == 0 ? DatasetDate : DatasetDateAtEnd ?? DatasetDate;
                return Json(new JsonObject { ["apiNamn"] = "AFR", ["senasteUppdateringsDatum"] = date });
            case "kodtabeller/jurformkoder":
                return Json(new JsonArray([.. _legalForms.Select(form => (JsonNode)new JsonObject
                {
                    ["kod"] = form.Code,
                    ["klartext"] = form.Name,
                })]));
            case "kodtabeller/kommunkoder":
                return Json(new JsonArray(
                    new JsonObject { ["kod"] = "0180", ["klartext"] = "Stockholm" },
                    new JsonObject { ["kod"] = "1480", ["klartext"] = "Göteborg" }));
            case "juridiskaenheter/count":
                return Count(_legalForms.Sum(form => CountOf(form.Code)) + EntitiesOutsideTheCodeTable, path);
        }

        if (LegalFormCountPath().Match(path) is { Success: true } counted)
            return Count(CountOf(counted.Groups[1].Value), path);

        if (LegalFormPagePath().Match(path) is { Success: true } paged
            && _rows.TryGetValue(paged.Groups[1].Value, out var rows))
        {
            var limit = int.Parse(paged.Groups[2].Value, CultureInfo.InvariantCulture);
            var cursor = paged.Groups[3].Success
                ? int.Parse(paged.Groups[3].Value, CultureInfo.InvariantCulture)
                : 0;
            var page = rows.Skip(cursor).Take(limit).ToList();
            var next = cursor + page.Count;
            return Json(new JsonObject
            {
                ["jes"] = new JsonArray([.. page.Select(row => row.DeepClone())]),
                ["pagination"] = new JsonObject
                {
                    ["nextCursorId"] = next,
                    ["limit"] = limit,
                    ["hasMore"] = next < rows.Count,
                },
            });
        }

        return ScbRecordingHandler.Problem(HttpStatusCode.NotFound, """{"title":"Not Found","status":404}""");
    }

    public static HttpResponseMessage Json(JsonNode body) => ScbRecordingHandler.Json(body.ToJsonString());

    private int CountOf(string code) =>
        (_rows.TryGetValue(code, out var rows) ? rows.Count : 0) + CountedAbove.GetValueOrDefault(code);

    private static HttpResponseMessage Count(int count, string path) =>
        Json(new JsonObject { ["count"] = count, ["path"] = "/v1/" + path });

    [GeneratedRegex(@"^juridiskaenheter/juridiskform/(\d+)/count$")]
    private static partial Regex LegalFormCountPath();

    [GeneratedRegex(@"^juridiskaenheter/juridiskform/(\d+)/full\?limit=(\d+)(?:&cursorId=(\d+))?$")]
    private static partial Regex LegalFormPagePath();
}
