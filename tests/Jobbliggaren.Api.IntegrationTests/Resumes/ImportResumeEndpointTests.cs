using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Wordprocessing;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Persistence;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

// Fas 4 STEG B / B1a + CV-pivot 5c — HTTP wiring for the F4-8 import port, now the in-place
// "spara direkt" flow (R4): /import runs import THEN always auto-promotes (two sends, two
// UnitOfWork — 5a CTO-bind §3) and returns the composed outcome. These assertions cover the
// ENDPOINT surface: the auth gate, multipart parsing (incl. the new personnummerAcknowledged +
// name form fields), the size/format gates, and the outcome→HTTP mapping. The Promoted (201)
// path needs a Confident parse the real extractor cannot yield from a stub, so it is proven at
// the unit level (AutoPromoteParsedResumeCommandHandlerTests.Handle_CleanConfidentParse_*); here
// a degraded stub deterministically LeftPending(ParseNotConfident) → 200. The consent re-POST
// wiring IS proven end-to-end below with a real personnummer-bearing DOCX: the finding surfaces
// (dialog trigger) and the acknowledge flag threads through to the file capture.
[Collection("Api")]
public class ImportResumeEndpointTests(ApiFactory factory)
{
    private readonly ApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    // "%PDF-1.7" — a real PDF magic prefix so CvFileSignature resolves Pdf. The 8-byte
    // stub has no usable text layer, so the fail-soft extractor yields a degraded parse;
    // the artifact still persists (first-class degraded parse, OQ5) and, being not-Confident,
    // auto-promote leaves it PendingReview → 200 LeftPending(ParseNotConfident).
    private static readonly byte[] PdfBytes = [0x25, 0x50, 0x44, 0x46, 0x2D, 0x31, 0x2E, 0x37];

    private const string DocxContentType =
        "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    // A scanner-valid personnummer (parity AutoPromoteParsedResumeCommandHandlerTests) placed in
    // real DOCX body text so the authoritative server-side scan finds it — the only way to
    // exercise the flagged-capture path black-box (a stub has no text to scan).
    private const string ValidPersonnummer = "811218-9876";

    private async Task AuthenticateAsync(CancellationToken ct)
    {
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            _factory, email: $"import-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
    }

    private static MultipartFormDataContent FileForm(byte[] bytes, string fileName, string contentType)
        => FileForm(bytes, fileName, contentType, acknowledged: null, name: null);

    private static MultipartFormDataContent FileForm(
        byte[] bytes, string fileName, string contentType, bool? acknowledged, string? name)
    {
        var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var form = new MultipartFormDataContent { { part, "file", fileName } };
        if (acknowledged is not null)
            form.Add(new StringContent(acknowledged.Value ? "true" : "false"), "personnummerAcknowledged");
        if (name is not null)
            form.Add(new StringContent(name), "name");
        return form;
    }

    // resume_files is write-once with no soft-delete filter, keyed by ParsedResumeId — a captured
    // original is directly visible. Projects only the id (never the sealed bytea → no DEK needed).
    private async Task<bool> OriginalFileCapturedAsync(string parsedResumeId, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var parsedId = new ParsedResumeId(Guid.Parse(parsedResumeId));
        return await db.ResumeFiles.AsNoTracking().AnyAsync(f => f.ParsedResumeId == parsedId, ct);
    }

    [Fact]
    public async Task POST_import_without_auth_returns_401()
    {
        var ct = TestContext.Current.CancellationToken;
        using var form = FileForm(PdfBytes, "cv.pdf", "application/pdf");
        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task POST_import_without_file_part_returns_400()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        // A valid multipart form that simply omits the "file" part.
        using var form = new MultipartFormDataContent { { new StringContent("x"), "note" } };
        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task POST_import_malformed_multipart_returns_400_not_500()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        // multipart content-type but a body that contains no valid boundary parts.
        using var body = new StringContent("not-a-real-multipart-body");
        body.Headers.Remove("Content-Type");
        body.Headers.TryAddWithoutValidation("Content-Type", "multipart/form-data; boundary=zzz");
        var response = await _client.PostAsync("/api/v1/resumes/import", body, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task POST_import_degraded_pdf_returns_200_LeftPending_ParseNotConfident_no_cv_content()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = FileForm(PdfBytes, "cv.pdf", "application/pdf");

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        // A degraded (not-Confident) parse is not clean → auto-promote leaves it pending → 200.
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        json.GetProperty("outcome").GetString().ShouldBe("LeftPending");
        json.GetProperty("blockReason").GetString().ShouldBe("ParseNotConfident");
        json.TryGetProperty("resumeId", out var resumeId).ShouldBeTrue();
        resumeId.ValueKind.ShouldBe(JsonValueKind.Null);

        var id = json.GetProperty("parsedResumeId").GetString();
        id.ShouldNotBeNullOrEmpty();
        Guid.Parse(id!).ShouldNotBe(Guid.Empty);

        // The composed outcome carries the PII-free finding, never CV-PII content.
        json.GetProperty("personnummer").GetProperty("found").GetBoolean().ShouldBeFalse();
        json.TryGetProperty("rawText", out _).ShouldBeFalse();
        json.TryGetProperty("content", out _).ShouldBeFalse();

        // The reader got no text from it, so the file is not stored, and the review page can say so.
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeFalse();
        (await OriginalFileCapturedAsync(id!, ct)).ShouldBeFalse();
        (await ReviewSaysItHasAnOriginalAsync(id!, ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task POST_import_scanned_pdf_is_left_for_review_as_a_scan_and_is_not_stored()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = FileForm(CvPdfFixtures.ScannedPage(), "cv.pdf", CvPdfFixtures.ContentType);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("blockReason").GetString().ShouldBe("ParseNotConfident");
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeFalse();

        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBeFalse();
        var parsed = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/resumes/parsed/{parsedId}", ct);
        parsed.GetProperty("confidence").GetProperty("fallback").GetString().ShouldBe("ScannedImageNoText");
        parsed.GetProperty("hasOriginal").GetBoolean().ShouldBeFalse();
    }

    // #2556: a typed CV with a scanned certificate last is saved as a CV, its file is not, and the saved CV names the
    // page until its import is purged.
    [Fact]
    public async Task POST_import_pdf_with_a_scanned_last_page_saves_the_cv_names_the_page_and_stores_no_file()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = FileForm(
            CvPdfFixtures.WithAScannedLastPage(CvPdfFixtures.DeveloperThenWarehouseCv), "cv.pdf", CvPdfFixtures.ContentType);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeFalse();
        UnreadPages(json).ShouldBe([2]);
        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBeFalse();

        var saved = $"/api/v1/resumes/{json.GetProperty("resumeId").GetString()}";
        UnreadPages(await _client.GetFromJsonAsync<JsonElement>(saved, ct)).ShouldBe([2]);

        // What ParsedResumeRetentionJob does 30 days after the CV was saved.
        using (var scope = _factory.Services.CreateScope())
        {
            var importId = new ParsedResumeId(Guid.Parse(parsedId));
            (await scope.ServiceProvider.GetRequiredService<AppDbContext>().ParsedResumes
                .IgnoreQueryFilters().Where(p => p.Id == importId).ExecuteDeleteAsync(ct)).ShouldBe(1);
        }

        UnreadPages(await _client.GetFromJsonAsync<JsonElement>(saved, ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task POST_import_pdf_with_a_scanned_last_page_and_a_pnr_is_never_stored(bool acknowledged)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = FileForm(
            CvPdfFixtures.WithAScannedLastPage([$"Personnummer: {ValidPersonnummer}", .. CvPdfFixtures.DeveloperThenWarehouseCv]),
            "cv.pdf", CvPdfFixtures.ContentType, acknowledged, name: null);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("blockReason").GetString().ShouldBe("PersonnummerPresent");
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeFalse();
        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBeFalse();
        var parsed = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/resumes/parsed/{parsedId}", ct);
        UnreadPages(parsed.GetProperty("confidence")).ShouldBe([2]);
    }

    private static int[] UnreadPages(JsonElement json)
    {
        var unread = json.GetProperty("unread");
        unread.EnumerateObject().Select(property => property.Name).ShouldBe(["pages", "hasOtherPart"], ignoreOrder: true);
        unread.GetProperty("hasOtherPart").GetBoolean().ShouldBeFalse();
        return [.. unread.GetProperty("pages").EnumerateArray().Select(page => page.GetInt32())];
    }

    private async Task<bool> ReviewSaysItHasAnOriginalAsync(string parsedResumeId, CancellationToken ct) =>
        (await _client.GetFromJsonAsync<JsonElement>($"/api/v1/resumes/parsed/{parsedResumeId}", ct))
            .GetProperty("hasOriginal").GetBoolean();

    // The header is scanned although the main text is empty, and an acknowledge stores nothing.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task POST_import_docx_with_an_empty_main_text_and_a_pnr_in_its_header_is_never_stored(bool acknowledged)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var docx = CvDocxFixtures.BuildDocxWithOnlyAHeader($"Personnummer: {ValidPersonnummer}");
        using var form = FileForm(docx, "cv.docx", DocxContentType, acknowledged, name: null);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("personnummer").GetProperty("found").GetBoolean().ShouldBeTrue();
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeFalse();
        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBeFalse();
        (await ReviewSaysItHasAnOriginalAsync(parsedId, ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task POST_import_accepts_name_and_acknowledge_form_fields()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        // A clean (no-pnr) stub with both new fields present — the endpoint must read them without
        // error. The stub is degraded, so the acknowledge is inert and the name is never applied
        // (auto-promote LeftPending precedes name use); this asserts only the parse succeeds.
        using var form = FileForm(
            PdfBytes, "cv.pdf", "application/pdf", acknowledged: true, name: "Anna Andersson");

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("outcome").GetString().ShouldBe("LeftPending");
        json.GetProperty("parsedResumeId").GetString().ShouldNotBeNullOrEmpty();
    }

    [Fact]
    public async Task POST_import_pnr_in_docx_without_acknowledge_surfaces_finding_and_captures_no_file()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var docx = CvDocxFixtures.BuildDocx("Anna Andersson", $"Personnummer: {ValidPersonnummer}");
        using var form = FileForm(docx, "cv.docx", DocxContentType);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        // The finding surfaces (the FE's consent-dialog trigger) — PII-free: a bool + count, no value.
        var personnummer = json.GetProperty("personnummer");
        personnummer.GetProperty("found").GetBoolean().ShouldBeTrue();
        personnummer.GetProperty("count").GetInt32().ShouldBeGreaterThanOrEqualTo(1);
        personnummer.GetProperty("foundOutsideText").GetBoolean().ShouldBeFalse();

        // Auto-promote stays pending on the personnummer (never lifts — 5b B3/B4).
        json.GetProperty("outcome").GetString().ShouldBe("LeftPending");
        json.GetProperty("blockReason").GetString().ShouldBe("PersonnummerPresent");

        // Fail-closed: no acknowledge → the flagged original is NOT captured (5b Gate D).
        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBeFalse();

        // It may be stored, which is another thing than that it was: the web asks for consent on this answer.
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task POST_import_pnr_in_docx_with_acknowledge_captures_the_original_file()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var docx = CvDocxFixtures.BuildDocx("Anna Andersson", $"Personnummer: {ValidPersonnummer}");
        using var form = FileForm(docx, "cv.docx", DocxContentType, acknowledged: true, name: null);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);

        // Consent stores the FILE, never the content: the parse still stays pending on the
        // personnummer (5b B3 — original-file-only), so routing is unchanged.
        json.GetProperty("personnummer").GetProperty("found").GetBoolean().ShouldBeTrue();
        json.GetProperty("outcome").GetString().ShouldBe("LeftPending");
        json.GetProperty("blockReason").GetString().ShouldBe("PersonnummerPresent");

        // The acknowledge threaded through to the capture: the sealed original now exists. This is
        // the endpoint-wiring guarantee (the aggregate biconditional + seal are proven in 5b's
        // handler + Testcontainers tests; here we prove the form field reaches the command).
        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBeTrue();
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeTrue();
        (await ReviewSaysItHasAnOriginalAsync(parsedId, ct)).ShouldBeTrue();
    }

    // #2556 — the CV's text does not show the number, but the file that would be kept holds it.
    [Theory]
    [InlineData("cv.pdf", null, false)]
    [InlineData("cv.pdf", true, true)]
    [InlineData("cv.docx", null, false)]
    [InlineData("cv.docx", true, true)]
    public async Task POST_import_pnr_beside_the_text_is_found_and_the_file_needs_consent(
        string fileName, bool? acknowledged, bool stored)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = fileName == "cv.pdf"
            ? FileForm(
                CvPdfFixtures.WithTitle(CvPdfFixtures.DeveloperThenWarehouseCv, $"CV {ValidPersonnummer}"),
                fileName, CvPdfFixtures.ContentType, acknowledged, name: null)
            : FileForm(
                CvDocxFixtures.WithTitle(CvDocxFixtures.ConfidentSwedishDeveloperCv(), $"CV {ValidPersonnummer}"),
                fileName, DocxContentType, acknowledged, name: null);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("personnummer").GetProperty("count").GetInt32().ShouldBe(1);
        json.GetProperty("personnummer").GetProperty("foundOutsideText").GetBoolean().ShouldBeTrue();
        json.GetProperty("blockReason").GetString().ShouldBe("PersonnummerPresent");
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeTrue();
        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBe(stored);
        (await _client.GetFromJsonAsync<JsonElement>($"/api/v1/resumes/parsed/{parsedId}", ct))
            .GetProperty("personnummer").GetProperty("foundOutsideText").GetBoolean().ShouldBeTrue();
    }

    // #2358 — a line too long for any field is left out of the saved CV (ADR 0194, known limits). The CV is
    // saved all the same, and the original that holds the line is kept.
    [Fact]
    public async Task POST_import_docx_with_an_education_line_over_the_cap_saves_the_cv_and_keeps_the_original()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var docx = CvDocxFixtures.BuildDocx(
            "Testa Testsson", "testa@example.com", "070-123 45 67", "Profil", "Testledare med vana av stora system.",
            "Arbetslivserfarenhet", "Testledare — Kund Ett AB", "2020 – 2023", "Ledde testarbetet.",
            "Utbildning", "Civilingenjör — Exempeluniversitetet", "2012 – 2017",
            "R" + new string('a', 2_100) + ".", "Utbytesår i Exempelstad.", "Kompetenser", "C#, PostgreSQL");
        using var form = FileForm(docx, "cv.docx", DocxContentType);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        (await OriginalFileCapturedAsync(json.GetProperty("parsedResumeId").GetString()!, ct)).ShouldBeTrue();
        json.GetProperty("canStoreOriginal").GetBoolean().ShouldBeTrue();

        var saved = await _client.GetStringAsync($"/api/v1/resumes/{json.GetProperty("resumeId").GetString()}", ct);
        saved.ShouldContain("Exempeluniversitetet");
        saved.ShouldNotContain("Exempelstad");
        saved.ShouldNotContain("Raaaa");
    }

    // The import and the automatic save are two transactions. When the second fails the first is saved, so the answer
    // is a CV left pending and never "nothing was saved". The reconciler completes or throws (its contract).
    [Fact]
    public async Task POST_import_whose_automatic_save_fails_answers_that_the_cv_is_left_pending()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var logs = new CapturingLoggerProvider();
        using var host = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ILoggerProvider>(logs);
            services.RemoveAll<IResumeReviewReconciler>();
            services.AddScoped<IResumeReviewReconciler, FailingReconciler>();
        }));
        using var client = host.CreateClient();
        client.DefaultRequestHeaders.Authorization = _client.DefaultRequestHeaders.Authorization;
        var docx = CvDocxFixtures.BuildDocx(
            "Testa Testsson", "testa@example.com", "Arbetslivserfarenhet", "Testledare — Kund Ett AB", "2020 – 2023",
            "Ledde testarbetet.");
        using var form = FileForm(docx, "cv.docx", DocxContentType);

        var response = await client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("outcome").GetString().ShouldBe("LeftPending");
        json.GetProperty("blockReason").ValueKind.ShouldBe(JsonValueKind.Null);
        json.GetProperty("resumeId").ValueKind.ShouldBe(JsonValueKind.Null);

        // The answer hides the failure from the user, so the log is where it is seen.
        logs.Logs.ShouldContain(log =>
            log.Level >= LogLevel.Error && log.Message.Contains("AutoPromoteParsedResumeCommand", StringComparison.Ordinal));

        // What the answer rests on: the draft can be opened, its file is stored, and no CV was saved.
        var parsedId = json.GetProperty("parsedResumeId").GetString()!;
        (await OriginalFileCapturedAsync(parsedId, ct)).ShouldBeTrue();
        var draft = await _client.GetFromJsonAsync<JsonElement>($"/api/v1/resumes/parsed/{parsedId}", ct);
        draft.GetProperty("blockReason").ValueKind.ShouldBe(JsonValueKind.Null);
        var saved = await _client.GetFromJsonAsync<JsonElement>("/api/v1/resumes", ct);
        saved.GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    // The refusal names the field, so it comes before the import: nothing is saved.
    [Fact]
    public async Task POST_import_with_too_long_a_name_is_refused_and_saves_nothing()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = FileForm(
            CvDocxFixtures.BuildDocx("Testa Testsson"), "cv.docx", DocxContentType,
            acknowledged: null, name: new string('a', Resume.MaxNameLength + 1));

        var before = await ParsedCountAsync(ct);
        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ParsedCountAsync(ct)).ShouldBe(before);
    }

    private async Task<int> ParsedCountAsync(CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().ParsedResumes
            .IgnoreQueryFilters().CountAsync(ct);
    }

    private sealed class FailingReconciler : IResumeReviewReconciler
    {
        public ValueTask ReconcileAsync(
            Resume resumeAggregate, IReadOnlyCollection<string>? autoResolveCriteria, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("The ledger could not be written.");
    }

    // Known limit, ADR 0192 D19: below a dated entry that lacks a field, an undated entry written as two Word list
    // items is text when no vocabulary knows its employer or school, so no entry is left that has both its names. The
    // CV is saved with the section as text (ADR 0196, amendment 2026-12-28). Without the list the undated entry is
    // saved as an entry. '*' opens a list item.
    [Theory]
    [InlineData("Arbetslivserfarenhet|2020 - 2023|Testledare|Exempelbutiken||*Säljare|*Provhuset")]
    [InlineData("Arbetslivserfarenhet|Testledare|2020 - 2023|Exempelbutiken||*Säljare|*Provhuset")]
    [InlineData("Arbetslivserfarenhet|Testledare|2020 - 2023||*Säljare|*Provhuset")]
    [InlineData("Arbetslivserfarenhet|Frilansfotograf|2018 - 2023||*Fotograferade bröllop|*Redigerade bilder")]
    [InlineData("Arbetslivserfarenhet|Föräldraledig 2019 - 2020||*Butiksbiträde|*Betahuset")]
    [InlineData("Utbildning|2020 - 2023|Civilekonom|Exempelskolan||*Gymnasieexamen|*Provgymnasiet")]
    [InlineData("Utbildning|Civilekonom|2020 - 2023||*Gymnasieexamen|*Provgymnasiet")]
    public async Task POST_import_docx_with_its_only_whole_entry_as_two_list_items_saves_the_section_as_text(string section)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        (await SavedAsync(asList: false)).Entries.ShouldBe(1);

        var (entries, sections) = await SavedAsync(asList: true);
        entries.ShouldBe(0);
        var text = sections.ShouldHaveSingleItem();
        text.GetProperty("heading").GetString().ShouldBe(section.Split('|')[0]);
        text.GetProperty("entries").EnumerateArray()
            .SelectMany(entry => entry.GetProperty("lines").EnumerateArray()).Select(line => line.GetString()!.TrimStart('•', ' '))
            .ShouldBe(section.Split('|', StringSplitOptions.RemoveEmptyEntries)[1..].Select(line => line.TrimStart('*')));

        // How many entries of the section's kind the saved CV has, and its text.
        async Task<(int Entries, JsonElement[] Sections)> SavedAsync(bool asList)
        {
            string[] lines = ["Testa Testsson", "testa@example.com", "070-123 45 67", .. section.Split('|')];
            using var form = FileForm(
                CvDocxFixtures.BuildDocx([.. lines.Select(line => Line(line, asList))]), "cv.docx", DocxContentType);
            using var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            var resumeId = (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("resumeId").GetString();
            var content = (await _client.GetFromJsonAsync<JsonElement>($"/api/v1/resumes/{resumeId}", ct))
                .GetProperty("versions")[0].GetProperty("content");
            return (content.GetProperty(section.StartsWith("Utbildning", StringComparison.Ordinal) ? "educations" : "experiences")
                .GetArrayLength(), [.. content.GetProperty("sections").EnumerateArray()]);
        }

        static Paragraph Line(string line, bool asList)
        {
            // A plain <w:p/> gives no blank line (#1805).
            if (line.Length == 0)
                return new Paragraph(new ParagraphProperties());

            var paragraph = new Paragraph(new Run(new Text(line.TrimStart('*'))));
            if (asList && line.StartsWith('*'))
            {
                paragraph.PrependChild(new ParagraphProperties(new NumberingProperties(
                    new NumberingLevelReference { Val = 0 }, new NumberingId { Val = 1 })));
            }

            return paragraph;
        }
    }

    // #1741 — Word writes Shift+Enter as <w:br/> and a tab as <w:tab/> inside the run. The
    // personnummer is followed by a phone number.
    [Theory]
    [InlineData("line break")]
    [InlineData("tab")]
    public async Task POST_import_pnr_in_docx_beside_a_phone_across_a_line_break_or_tab_surfaces_the_finding(
        string separator)
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = FileForm(ContactBlockDocx(separator), "cv.docx", DocxContentType);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        json.GetProperty("personnummer").GetProperty("found").GetBoolean().ShouldBeTrue();
        json.GetProperty("blockReason").GetString().ShouldBe("PersonnummerPresent");
    }

    private static byte[] ContactBlockDocx(string separator)
    {
        OpenXmlElement Separator() => separator switch
        {
            "line break" => new Break(),
            "tab" => new TabChar(),
            _ => throw new ArgumentOutOfRangeException(nameof(separator), separator, null),
        };

        return CvDocxFixtures.BuildDocx(new Paragraph(new Run(
            new Text("Anna Andersson"), Separator(),
            new Text(ValidPersonnummer), Separator(),
            new Text("070-123 45 67"))));
    }

    [Fact]
    public async Task POST_import_response_never_echoes_the_personnummer_value()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        var docx = CvDocxFixtures.BuildDocx("Anna Andersson", $"Personnummer: {ValidPersonnummer}");
        using var form = FileForm(docx, "cv.docx", DocxContentType);

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);
        var raw = await response.Content.ReadAsStringAsync(ct);

        // Invariant 1 / 5b B6-B7: the finding is surfaced as count + kinds + a bool, never the
        // value — neither the hyphenated nor the digit-only form may appear on the wire.
        raw.ShouldNotContain(ValidPersonnummer);
        raw.ShouldNotContain(ValidPersonnummer.Replace("-", ""));
    }

    [Fact]
    public async Task POST_import_unsupported_format_returns_400()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);
        using var form = FileForm([0xDE, 0xAD, 0xBE, 0xEF], "cv.bin", "application/octet-stream");
        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task POST_import_file_over_10mb_returns_400()
    {
        var ct = TestContext.Current.CancellationToken;
        await AuthenticateAsync(ct);

        // One byte over the handler's 10 MiB FluentValidation floor, under the endpoint's
        // 11 MiB Kestrel body cap → the friendly size-validation 400 (not a hard 413).
        var oversize = new byte[10 * 1024 * 1024 + 1];
        oversize[0] = 0x25; // '%' — irrelevant; size validation fires before the format gate.
        using var form = FileForm(oversize, "big.pdf", "application/pdf");

        var response = await _client.PostAsync("/api/v1/resumes/import", form, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }
}
