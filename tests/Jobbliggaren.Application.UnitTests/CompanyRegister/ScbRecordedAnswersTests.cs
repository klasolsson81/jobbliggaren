using System.Net;
using System.Reflection;
using System.Text.Json;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// What this build does with SCB's own answers, as <c>tools/scb-afr-recording/record.sh</c> stored
/// them on 2026-12-15. The rows are legal form 84, the regions: public bodies, and no natural person
/// among them. Each row's telephone number, e-mail address and postal address were replaced by the
/// script before the file was written.
/// </summary>
public class ScbRecordedAnswersTests
{
    private const string ResourcePrefix = "Jobbliggaren.Application.UnitTests.CompanyRegister.Fixtures.scb-afr.";
    private const string RecordedLegalForm = "84";

    private static string Recorded(string name)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(ResourcePrefix + name + ".json")
            ?? throw new InvalidOperationException($"No recorded answer named {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static T Read<T>(string name) where T : class =>
        JsonSerializer.Deserialize<T>(Recorded(name)) ?? throw new InvalidOperationException($"{name} is null.");

    /// <summary>A code table as SCB sent it. The three block tables give the code as a number, the
    /// others as text; both are read as text here.</summary>
    private static Dictionary<string, string> CodeTable(string name)
    {
        using var document = JsonDocument.Parse(Recorded(name));
        return document.RootElement.EnumerateArray().ToDictionary(
            row => row.GetProperty("kod").ValueKind == JsonValueKind.Number
                ? row.GetProperty("kod").GetRawText()
                : row.GetProperty("kod").GetString()!,
            row => row.GetProperty("klartext").GetString()!,
            StringComparer.Ordinal);
    }

    private static Dictionary<string, string> Municipalities() =>
        Read<List<ScbAfrCodeRow>>("kommunkoder").ToDictionary(
            row => row.Kod!.Trim(), row => row.Klartext!.Trim(), StringComparer.Ordinal);

    // ---------------------------------------------------------------- the block code tables

    [Fact]
    public void ThePostTable_HasOneCodeThatAcceptsAdvertising_AndItIsTheOneThisBuildReads()
    {
        var table = CodeTable("reklamsparrtypkoder");

        table.ShouldBe(new Dictionary<string, string>
        {
            ["1"] = "Tar emot reklam",
            ["2"] = "Har frånsagt sig reklam",
        });
        ScbAdvertisingBlockCodes.AcceptsPost.Order().ShouldBe([1]);
    }

    [Fact]
    public void TheTelephoneTable_HasOneCodeThatIsNotBlocked_AndItIsTheOneThisBuildReads()
    {
        var table = CodeTable("telefonsparrtypkoder");

        table.ShouldBe(new Dictionary<string, string>
        {
            ["1"] = "Ej telefonnummerspärrat",
            ["2"] = "Telefonnummerspärr telemarketing",
            ["3"] = "Nix-telefon",
        });
        ScbAdvertisingBlockCodes.AcceptsTelephone.Order().ShouldBe([1]);
    }

    [Fact]
    public void TheEmailTable_HasOneCodeThatIsNotBlocked_AndItIsTheOneThisBuildReads()
    {
        var table = CodeTable("epostsparrtypkoder");

        table.ShouldBe(new Dictionary<string, string>
        {
            ["1"] = "Ej epostspärrat",
            ["2"] = "Epostspärrat",
        });
        ScbAdvertisingBlockCodes.AcceptsEmail.Order().ShouldBe([1]);
    }

    [Fact]
    public void EveryCombinationOfRecordedCodes_IsABlock_ExceptAcceptanceOnAllThreeChannels()
    {
        var post = CodeTable("reklamsparrtypkoder").Keys.Select(int.Parse).ToList();
        var telephone = CodeTable("telefonsparrtypkoder").Keys.Select(int.Parse).ToList();
        var email = CodeTable("epostsparrtypkoder").Keys.Select(int.Parse).ToList();

        var open = (
            from p in post
            from t in telephone
            from e in email
            where !ScbAdvertisingBlockCodes.IsBlocked(p, t, e)
            select (p, t, e)).ToList();

        open.ShouldBe([(1, 1, 1)]);
    }

    // ---------------------------------------------------------------- status and legal forms

    [Fact]
    public void TheStatusTable_HasThreeCodes_AndOnlyTheOperatingOneMapsToActive()
    {
        var table = CodeTable("ftgstatkoder");

        table.ShouldBe(new Dictionary<string, string>
        {
            ["0"] = "Har aldrig varit verksam",
            ["1"] = "Är verksam",
            ["9"] = "Är ej längre verksam",
        });
        table.Keys.Where(code => ScbLegalEntityFilter.MapStatus(code) == CompanyRegisterStatus.Active)
            .ShouldBe(["1"]);
    }

    [Fact]
    public void TheLegalFormTable_NamesTheFourExcludedForms_AndEveryOtherFormIsWalked()
    {
        var table = Read<List<ScbAfrCodeRow>>("jurformkoder");
        var names = table.ToDictionary(row => row.Kod!, row => row.Klartext!, StringComparer.Ordinal);

        names[ScbExcludedLegalForms.NaturalPersons].ShouldBe("Fysiska personer");
        names[ScbExcludedLegalForms.SimplePartnerships].ShouldBe("Enkla bolag");
        names[ScbExcludedLegalForms.ShippingPartnerships].ShouldBe("Partrederier");
        names[ScbExcludedLegalForms.UndividedEstates].ShouldBe("Oskiftade dödsbon");

        var notWalked = new List<string>();
        foreach (var row in table)
        {
            // The client stops the run on a code it cannot read, so every recorded one must parse.
            ScbLegalFormCode.TryCreate(row.Kod, out var code).ShouldBeTrue();
            if (!ScbTraversedLegalForm.TryCreate(code!, out _))
                notWalked.Add(code!.Value);
        }

        notWalked.Order().ShouldBe(["10", "21", "22", "91"]);
        table.Count.ShouldBe(35);
    }

    // ---------------------------------------------------------------- counts and the dataset date

    [Fact]
    public void ACountAnswer_EchoesThePathThisBuildAsksFor()
    {
        ScbLegalFormCode.TryCreate(RecordedLegalForm, out var code).ShouldBeTrue();

        var form = Read<ScbAfrCount>("form-84-count");
        var register = Read<ScbAfrCount>("register-count");

        form.Path.ShouldBe("/v1/" + ScbAfrPaths.LegalFormCount(code!));
        register.Path.ShouldBe("/v1/" + ScbAfrPaths.RegisterCount);
        form.Count.ShouldBe(Read<ScbAfrLegalEntityPage>("form-84-full").Jes!.Count);
        register.Count!.Value.ShouldBeGreaterThan(form.Count!.Value);
    }

    [Fact]
    public void TheApiInfoAnswer_CarriesADatasetDate()
    {
        Read<ScbAfrApiInfo>("api-info").SenasteUppdateringsDatum.ShouldNotBeNullOrWhiteSpace();
    }

    // ---------------------------------------------------------------- rows

    [Fact]
    public void ARecordedPage_MapsToRecordsTheIngestFilterKeeps()
    {
        var page = Read<ScbAfrLegalEntityPage>("form-84-full");
        var municipalities = Municipalities();

        var records = page.Jes!.Select(row => ScbLegalEntityRowMapper.Map(row, municipalities)).ToList();

        records.Count.ShouldBe(20);
        foreach (var record in records)
        {
            record.OrganizationNumber.ShouldMatch("^[0-9]{10}$");
            record.Name.ShouldNotBeNullOrWhiteSpace();
            record.LegalFormCode.ShouldBe(RecordedLegalForm);
            record.RawStatusCode.ShouldBe("1");
            record.HasNaturalPersonIdentity.ShouldBeFalse();
            record.HasAdvertisingBlock.ShouldBeFalse();
            record.SeatMunicipalityName.ShouldNotBeNullOrWhiteSpace();
            record.SniCodes.Count.ShouldBeInRange(1, ScbLegalEntityRowMapper.MaxSniCodes);
        }

        var filtered = ScbLegalEntityFilter.Apply(records);
        filtered.ExcludedTotal.ShouldBe(0);
        filtered.Entries.Count.ShouldBe(20);
        filtered.Entries.ShouldAllBe(entry => entry.Status == CompanyRegisterStatus.Active);
    }

    [Fact]
    public void ARecordedRowsIndustryCodes_AreItsFiveHighestRanked_InScbsOrder()
    {
        using var raw = JsonDocument.Parse(Recorded("form-84-full"));
        var page = Read<ScbAfrLegalEntityPage>("form-84-full");
        var municipalities = Municipalities();

        var index = 0;
        foreach (var row in raw.RootElement.GetProperty("jes").EnumerateArray())
        {
            var expected = row.GetProperty("naringsgrenar").EnumerateArray()
                .OrderBy(industry => industry.GetProperty("rangordning").GetInt32())
                .Select(industry => industry.GetProperty("naringsgren").GetString()!)
                .Distinct(StringComparer.Ordinal)
                .Take(ScbLegalEntityRowMapper.MaxSniCodes)
                .ToList();

            ScbLegalEntityRowMapper.Map(page.Jes![index++], municipalities).SniCodes.ShouldBe(expected);
        }
    }

    [Fact]
    public void ThePageThisBuildHolds_HasNoneOfTheContactFieldsScbSent()
    {
        var raw = Recorded("form-84-full");
        // The premise: the recorded rows do carry the three fields, with their values replaced.
        raw.ShouldContain("\"tel\"");
        raw.ShouldContain("\"epost\"");
        raw.ShouldContain("\"postAdress\"");
        raw.ShouldContain("REDUCED");

        var held = JsonSerializer.Serialize(Read<ScbAfrLegalEntityPage>("form-84-full"));

        held.ShouldNotContain("\"tel\"");
        held.ShouldNotContain("\"epost\"");
        held.ShouldNotContain("postAdress");
        held.ShouldNotContain("REDUCED");
    }

    // ---------------------------------------------------------------- the cursor

    [Fact]
    public void TwoRecordedPages_FollowEachOtherOnScbsCursor()
    {
        var first = Read<ScbAfrLegalEntityPage>("form-84-page-1");
        var second = Read<ScbAfrLegalEntityPage>("form-84-page-2");
        var whole = Read<ScbAfrLegalEntityPage>("form-84-full");

        ScbCompanyRegisterClient.IsWellFormed(first, currentCursor: null).ShouldBeTrue();
        first.Pagination!.HasMore.ShouldBe(true);
        first.Pagination.NextCursorId.ShouldNotBeNull();

        ScbCompanyRegisterClient.IsWellFormed(second, first.Pagination.NextCursorId).ShouldBeTrue();
        second.Pagination!.NextCursorId.ShouldNotBe(first.Pagination.NextCursorId);

        // The second page begins where the first ended, in the order the whole form has.
        first.Jes!.Concat(second.Jes!).Select(row => row!.OrgNr)
            .ShouldBe(whole.Jes!.Take(10).Select(row => row!.OrgNr));
    }

    [Fact]
    public void TheLastRecordedPage_SaysNoMoreFollows_AndStillNamesACursor()
    {
        var whole = Read<ScbAfrLegalEntityPage>("form-84-full");

        whole.Pagination!.HasMore.ShouldBe(false);
        whole.Pagination.NextCursorId.ShouldNotBeNull();
        ScbCompanyRegisterClient.IsWellFormed(whole, currentCursor: null).ShouldBeTrue();
    }

    // ---------------------------------------------------------------- a run over the recording

    /// <summary>
    /// The client walks the recorded answers. Recorded: the dataset date, both code tables, legal
    /// form 84's count and its one page. Made up here, because the recording holds one legal form
    /// only: a count of zero for every other legal form, and a register count equal to form 84's.
    /// So this pins what the client does with SCB's own bytes for one form, and says nothing about
    /// the size of the register.
    /// </summary>
    [Fact]
    public async Task ARunOverTheRecordedAnswers_YieldsTheRecordedRows_AndLatchesNothing()
    {
        var formCount = Read<ScbAfrCount>("form-84-count").Count!.Value;
        var handler = new ScbRecordingHandler(path => path switch
        {
            "api-info" => ScbRecordingHandler.Json(Recorded("api-info")),
            "kodtabeller/jurformkoder" => ScbRecordingHandler.Json(Recorded("jurformkoder")),
            "kodtabeller/kommunkoder" => ScbRecordingHandler.Json(Recorded("kommunkoder")),
            "juridiskaenheter/juridiskform/84/count" => ScbRecordingHandler.Json(Recorded("form-84-count")),
            "juridiskaenheter/juridiskform/84/full?limit=5000" => ScbRecordingHandler.Json(Recorded("form-84-full")),
            "juridiskaenheter/count" => ScbRecordingHandler.Json(
                $$"""{"count":{{formCount}},"path":"/v1/juridiskaenheter/count"}"""),
            _ when path.EndsWith("/count", StringComparison.Ordinal) => ScbRecordingHandler.Json(
                $$"""{"count":0,"path":"/v1/{{path}}"}"""),
            _ => ScbRecordingHandler.Problem(HttpStatusCode.NotFound, """{"title":"Not Found","status":404}"""),
        });
        var client = new ScbCompanyRegisterClient(
            new HttpClient(handler) { BaseAddress = new Uri("https://apiafr.scb.se/v1/") },
            Options.Create(new ScbRegisterOptions { Enabled = true, ApiKey = "test-key-test-key-test-key" }),
            NullLogger<ScbCompanyRegisterClient>.Instance);

        var outcome = new ScbSyncOutcome();
        var records = new List<ScbCompanyRecord>();
        await foreach (var batch in client.StreamLegalEntitiesAsync(outcome, TestContext.Current.CancellationToken))
            records.AddRange(batch);

        records.Count.ShouldBe(formCount);
        outcome.TruncatedOrErrored.ShouldBeFalse();
        outcome.StoppedByStatusCode.ShouldBeNull();
        outcome.LegalFormsCounted.ShouldBe(35);
        outcome.LegalFormsTraversed.ShouldBe(31); // 35 codes, four of them excluded
        outcome.PagesFetched.ShouldBe(1);
        outcome.TotalRowsFetched.ShouldBe(formCount);
        outcome.ReconciliationGaps.ShouldBe(0);
        outcome.FailedLegalFormCount.ShouldBe(0);
        outcome.UnreadableRows.ShouldBe(0);
        outcome.MisroutedRows.ShouldBe(0);

        // One page was asked for, and it was form 84's: no other form had a row to fetch.
        handler.Requests.Select(request => request.RelativePath)
            .Where(path => path.Contains("/full", StringComparison.Ordinal))
            .ShouldBe(["juridiskaenheter/juridiskform/84/full?limit=5000"]);
    }
}
