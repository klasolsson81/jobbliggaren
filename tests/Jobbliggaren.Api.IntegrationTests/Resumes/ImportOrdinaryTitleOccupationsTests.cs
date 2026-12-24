using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

// #2365, #2213: an ordinary job title that is no occupation-name gives the right occupation group, both when a
// CV is imported and when the user types it in a picker. Through the real composition: the import endpoint, the
// real extractor, segmenter and deriver, the stored proposals and the search endpoints. Every CV is invented.
[Collection("Api")]
public class ImportOrdinaryTitleOccupationsTests(ApiFactory factory)
{
    [Theory]
    [InlineData("Lastbilschaufför", "Lastbilsförare m.fl.")]
    [InlineData("Lastbilschaufför, vikarie", "Lastbilsförare m.fl.")]
    [InlineData("Sjuksköterska (natt)", "Grundutbildade sjuksköterskor")]
    [InlineData("Lokalvårdare", "Städare")]
    [InlineData("Junior webbutvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("Software Engineer", "Mjukvaru- och systemutvecklare m.fl.")]
    [InlineData("Servitör", "Hovmästare och servitörer")]
    public async Task An_ordinary_title_in_a_cv_offers_its_one_occupation_group(string title, string group)
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);

        (await ImportAndReadOccupationsAsync(client, $"{title} — Exempelbolaget AB 2019 – 2024", ct)).ShouldBe([group]);
    }

    // A word of several groups would come as several preselected chips, of which all but one are wrong.
    [Fact]
    public async Task A_title_that_could_be_several_occupations_offers_none()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);

        (await ImportAndReadOccupationsAsync(client, "Chaufför — Exempelbolaget AB 2019 – 2024", ct)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("chaufför", "Lastbilsförare m.fl.")]
    [InlineData("chaufför", "Taxiförare m.fl.")]
    [InlineData("lokalvårdare", "Städare")]
    [InlineData("webbutvecklare", "Mjukvaru- och systemutvecklare m.fl.")]
    public async Task Both_searches_find_an_ordinary_title(string query, string group)
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);
        var q = Uri.EscapeDataString(query);

        var picker = await client.GetFromJsonAsync<JsonElement>($"/api/v1/job-ads/taxonomy/occupations/search?q={q}", ct);
        picker.GetProperty("rows").EnumerateArray().Select(r => r.GetProperty("groupLabel").GetString()).ShouldContain(group);

        var branch = await client.GetFromJsonAsync<JsonElement>($"/api/v1/me/company-watch-criteria/occupation-divisions?q={q}", ct);
        branch.GetProperty("occupations").EnumerateArray()
            .Select(o => o.GetProperty("label").GetString()).ShouldContain(group);
    }

    private async Task<HttpClient> SignedInClientAsync(CancellationToken ct)
    {
        var client = factory.CreateClient();
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            factory, email: $"ordinary-title-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
        return client;
    }

    private static async Task<IReadOnlyList<string?>> ImportAndReadOccupationsAsync(
        HttpClient client, string job, CancellationToken ct)
    {
        var docx = CvDocxFixtures.BuildDocx(["Anna Andersson", "anna.andersson@example.com", "Erfarenhet", job]);
        var part = new ByteArrayContent(docx);
        part.Headers.ContentType = new MediaTypeHeaderValue(CvDocxFixtures.ContentType);
        using var form = new MultipartFormDataContent { { part, "file", "cv.docx" } };
        var import = await client.PostAsync("/api/v1/resumes/import", form, ct);
        import.IsSuccessStatusCode.ShouldBeTrue();
        var id = (await import.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("parsedResumeId").GetGuid();

        var proposals = await client.GetFromJsonAsync<JsonElement>($"/api/v1/resumes/parsed/{id}/occupations", ct);
        return [.. proposals.EnumerateArray().Select(p => p.GetProperty("label").GetString())];
    }
}
