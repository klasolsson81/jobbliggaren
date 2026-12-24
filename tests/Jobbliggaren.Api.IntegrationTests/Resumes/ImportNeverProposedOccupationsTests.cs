using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Taxonomy;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.DeriveOccupationCodes;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.Resumes;

// #2365: a religious office is never proposed from a CV, and the user can still look it up. Through the real
// composition: the import endpoint, the real extractor, segmenter and deriver, the stored
// occupation_proposals column and the endpoints the guide and the pickers call. Every CV here is invented.
[Collection("Api")]
public class ImportNeverProposedOccupationsTests(ApiFactory factory)
{
    // "Kyrkoherde" is filed under "Chefer och ledare inom trossamfund".
    private const string CongregationLeaders = "x9mo_1VH_Rps";

    private static readonly string[] Offices = ["2L2s_EU8_PzR", "x5rn_vga_gRK", "wzeq_No2_LF1", CongregationLeaders];

    private readonly ApiFactory _factory = factory;

    [Fact]
    public async Task A_religious_office_beside_another_occupation_is_neither_stored_nor_offered()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);

        var id = await ImportAsync(client, ct, "Kyrkoherde — Exempelbolaget AB 2019 – 2024", "Fordonsmontör — Provfabriken AB 2012 – 2019");

        var stored = await ReadStoredOccupationProposalsAsync(id, ct);
        stored.ShouldContain("shkw_ojo_UL2");
        Offices.ShouldAllBe(office => !stored.Contains(office));
        (await ReadAsync(client, $"/api/v1/resumes/parsed/{id}/occupations", ct)).EnumerateArray()
            .Select(p => p.GetProperty("conceptId").GetString()).ShouldBe(["shkw_ojo_UL2"]);
    }

    [Fact]
    public async Task A_cv_with_only_a_religious_office_offers_no_occupation_and_says_so()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);

        var id = await ImportAsync(client, ct, "Kyrkoherde — Exempelbolaget AB 2019 – 2024");

        (await ReadStoredOccupationProposalsAsync(id, ct)).ShouldBe("[]");
        var source = await ReadAsync(client, "/api/v1/resumes/parsed/proposal-source", ct);
        source.GetProperty("parsedResumeId").GetGuid().ShouldBe(id);
        source.GetProperty("hasOccupationProposals").GetBoolean().ShouldBeFalse();
    }

    // What the settings dialog and the guide call with the CV's latest role, beside the two searches that
    // answer what the user types.
    [Fact]
    public async Task The_latest_role_proposes_no_religious_office_and_both_searches_still_find_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);

        (await ReadAsync(client, "/api/v1/saved-searches/derive?title=Kyrkoherde", ct))
            .GetProperty("candidates").GetArrayLength().ShouldBe(0);

        (await ReadAsync(client, "/api/v1/job-ads/taxonomy/occupations/search?q=kyrkoherde", ct))
            .GetRawText().ShouldContain(CongregationLeaders);
        (await ReadAsync(client, "/api/v1/me/company-watch-criteria/occupation-divisions?q=kyrkoherde", ct))
            .GetProperty("occupations").EnumerateArray()
            .Select(o => o.GetProperty("occupationGroupConceptId").GetString()).ShouldContain(CongregationLeaders);
    }

    // Every name the taxonomy files under the four groups, as the latest role. No part of it answers in
    // its place either.
    [Fact]
    public async Task No_name_of_a_religious_office_is_proposed()
    {
        var ct = TestContext.Current.CancellationToken;
        var handler = new DeriveOccupationCodesQueryHandler(_factory.Services.GetRequiredService<IOccupationCodeDeriver>());
        var names = (await OccupationNameOracle.LoadAsync()).Names.Where(n => Offices.Contains(n.GroupConceptId)).ToList();
        names.Select(n => n.GroupConceptId).Distinct().ShouldBe(Offices, ignoreOrder: true);

        foreach (var name in names)
        {
            (await handler.Handle(new DeriveOccupationCodesQuery(name.NameLabel), ct)).Candidates
                .ShouldBeEmpty(name.NameLabel);
        }
    }

    // #2365, #2213: the taxonomy's words reach the same offices ("Domprost" is no occupation-name). The import
    // stores the word it matched on in plain text, so a proposal would state the faith twice.
    [Fact]
    public async Task No_word_of_a_religious_office_is_proposed_and_both_searches_still_find_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var index = _factory.Services.GetRequiredService<OccupationNameIndex>();
        var handler = new DeriveOccupationCodesQueryHandler(_factory.Services.GetRequiredService<IOccupationCodeDeriver>());
        var words = (await index.GetAsync(ct)).Words.Values
            .Where(w => w.Groups.Any(g => Offices.Contains(g.ConceptId)))
            .ToList();
        words.SelectMany(w => w.Groups).Select(g => g.ConceptId).Where(Offices.Contains).Distinct()
            .ShouldBe(Offices, ignoreOrder: true);
        words.Select(w => w.Word).ShouldContain("Domprost");

        foreach (var word in words)
        {
            (await handler.Handle(new DeriveOccupationCodesQuery(word.Word), ct)).Candidates
                .ShouldAllBe(c => !Offices.Contains(c.OccupationGroupConceptId), word.Word);
        }

        var client = await SignedInClientAsync(ct);
        var id = await ImportAsync(client, ct, "Domprost — Exempelbolaget AB 2019 – 2024", "Lokalvårdare — Provfabriken AB 2012 – 2019");
        var stored = await ReadStoredOccupationProposalsAsync(id, ct);
        stored.ShouldContain("Lokalvårdare");
        stored.ShouldNotContain("Domprost");
        Offices.ShouldAllBe(office => !stored.Contains(office));

        (await ReadAsync(client, "/api/v1/job-ads/taxonomy/occupations/search?q=domprost", ct))
            .GetRawText().ShouldContain(CongregationLeaders);
        (await ReadAsync(client, "/api/v1/me/company-watch-criteria/occupation-divisions?q=domprost", ct))
            .GetProperty("occupations").EnumerateArray()
            .Select(o => o.GetProperty("occupationGroupConceptId").GetString()).ShouldContain(CongregationLeaders);
    }

    // Klas, 2026-12-24: nor is an occupation that places its holder in a congregation, a party or a union, or one that
    // is usually described as building on the holder's own experience of mental ill-health. Three of the four are
    // filed under ordinary groups, so the stored name is what would tell it.
    [Fact]
    public async Task A_listed_occupation_is_not_stored_and_both_searches_still_find_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);

        var id = await ImportAsync(
            client, ct,
            "Kyrkvaktmästare — Exempelbolaget AB 2021 – 2024",
            "Riksdagsledamot — Exempelbolaget AB 2018 – 2021",
            "Ombudsman — Exempelbolaget AB 2015 – 2018",
            "Brukarspecialist — Exempelbolaget AB 2014 – 2015",
            "Fordonsmontör — Provfabriken AB 2012 – 2014");

        (await ReadAsync(client, $"/api/v1/resumes/parsed/{id}/occupations", ct)).EnumerateArray()
            .Select(p => p.GetProperty("conceptId").GetString()).ShouldBe(["shkw_ojo_UL2"]);
        var stored = await ReadStoredOccupationProposalsAsync(id, ct);
        stored.ShouldContain("shkw_ojo_UL2");
        foreach (var (name, group) in new[]
        {
            ("Kyrkvaktmästare", "df9D_e6y_61z"), ("Riksdagsledamot", "qVHD_Hj5_PXh"), ("Ombudsman", "vPP6_rsw_dck"),
            ("Brukarspecialist", "7fNG_sve_JWU"),
        })
        {
            stored.ShouldNotContain(name);
            stored.ShouldNotContain(group);
            (await ReadAsync(client, $"/api/v1/saved-searches/derive?title={Uri.EscapeDataString(name)}", ct))
                .GetProperty("candidates").GetArrayLength().ShouldBe(0, name);
            (await ReadAsync(client, $"/api/v1/job-ads/taxonomy/occupations/search?q={Uri.EscapeDataString(name)}", ct))
                .GetRawText().ShouldContain(group, customMessage: name);
            (await ReadAsync(client, $"/api/v1/me/company-watch-criteria/occupation-divisions?q={Uri.EscapeDataString(name)}", ct))
                .GetProperty("occupations").EnumerateArray()
                .Select(o => o.GetProperty("occupationGroupConceptId").GetString()).ShouldContain(group, name);
        }
    }

    // The group stays open to its other titles, and the stored proposal cites the one the CV may be read by.
    [Fact]
    public async Task Another_title_in_the_group_of_brukarspecialist_still_gives_the_group()
    {
        var ct = TestContext.Current.CancellationToken;
        var client = await SignedInClientAsync(ct);

        var id = await ImportAsync(
            client, ct, "Brukarspecialist — Exempelbolaget AB 2021 – 2024", "Mentalskötare — Provfabriken AB 2015 – 2021");

        (await ReadAsync(client, $"/api/v1/resumes/parsed/{id}/occupations", ct)).EnumerateArray()
            .Select(p => p.GetProperty("conceptId").GetString()).ShouldBe(["7fNG_sve_JWU"]);
        var stored = await ReadStoredOccupationProposalsAsync(id, ct);
        stored.ShouldContain("Mentalskötare");
        stored.ShouldNotContain("Brukarspecialist");
    }

    private async Task<HttpClient> SignedInClientAsync(CancellationToken ct)
    {
        var client = _factory.CreateClient();
        var sessionId = await AuthTestHelpers.RegisterAndGetSessionIdAsync(
            _factory, email: $"never-proposed-occ-{Guid.NewGuid():N}@jobbliggaren.test", ct: ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sessionId);
        return client;
    }

    private static async Task<Guid> ImportAsync(HttpClient client, CancellationToken ct, params string[] jobs)
    {
        var docx = CvDocxFixtures.BuildDocx(
            ["Anna Andersson", "anna.andersson@example.com", "Erfarenhet", .. jobs]);
        var part = new ByteArrayContent(docx);
        part.Headers.ContentType = new MediaTypeHeaderValue(CvDocxFixtures.ContentType);
        using var form = new MultipartFormDataContent { { part, "file", "cv.docx" } };
        var import = await client.PostAsync("/api/v1/resumes/import", form, ct);
        import.IsSuccessStatusCode.ShouldBeTrue();
        return (await import.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("parsedResumeId").GetGuid();
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string path, CancellationToken ct)
    {
        var response = await client.GetAsync(path, ct);
        response.IsSuccessStatusCode.ShouldBeTrue(path);
        return await response.Content.ReadFromJsonAsync<JsonElement>(ct);
    }

    private async Task<string> ReadStoredOccupationProposalsAsync(Guid parsedResumeId, CancellationToken ct)
    {
        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await connection.OpenAsync(ct);
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT occupation_proposals::text FROM parsed_resumes WHERE id = @id";
        command.Parameters.AddWithValue("id", parsedResumeId);
        var raw = await command.ExecuteScalarAsync(ct);
        await connection.CloseAsync();
        return raw.ShouldBeOfType<string>();
    }
}
