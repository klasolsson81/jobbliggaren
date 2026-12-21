using System.Net;
using System.Text.Json.Nodes;
using Jobbliggaren.Application.CompanyRegister.Abstractions;
using Jobbliggaren.Infrastructure.CompanyRegister;
using Jobbliggaren.Infrastructure.CompanyRegister.Scb;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.CompanyRegister;

/// <summary>
/// The walk over the register, run against <see cref="SimulatedScb"/>. The register in these tests is
/// invented; what they pin is which requests the client sends, in which order, and what it does with
/// each answer. The states in which SCB does not deliver the whole register (a count that does not
/// match, a cursor that does not move, a row of another legal form) are ones this build has not seen
/// SCB produce, and each test asserts only that the run then stops or latches.
/// </summary>
public class ScbCompanyRegisterClientTraversalTests
{
    private const int PageLimit = 2;

    private static (ScbCompanyRegisterClient Client, ScbRecordingHandler Handler, ScbCapturedLogs Logs) Build(
        SimulatedScb scb)
    {
        var logs = new ScbCapturedLogs();
        var factory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        var handler = new ScbRecordingHandler(scb.Respond);
        var http = new HttpClient(handler) { BaseAddress = new Uri("https://apiafr.scb.se/v1/") };
        var client = new ScbCompanyRegisterClient(
            http,
            Options.Create(new ScbRegisterOptions
            {
                Enabled = true,
                ApiKey = "test-key-test-key-test-key",
                PageLimit = PageLimit,
            }),
            factory.CreateLogger<ScbCompanyRegisterClient>());
        return (client, handler, logs);
    }

    private static async Task<(ScbSyncOutcome Outcome, List<ScbCompanyRecord> Records)> RunAsync(
        ScbCompanyRegisterClient client)
    {
        var outcome = new ScbSyncOutcome();
        var records = new List<ScbCompanyRecord>();
        await foreach (var batch in client.StreamLegalEntitiesAsync(outcome, TestContext.Current.CancellationToken))
            records.AddRange(batch);
        return (outcome, records);
    }

    /// <summary>Seven legal forms: natural persons, the two partnerships and estates (never walked),
    /// two with rows, one empty.</summary>
    private static SimulatedScb Register() => new SimulatedScb()
        .WithLegalForm("10", "Fysiska personer",
            SimulatedScb.Row("9001011234", "10", name: "Anna Andersson"),
            SimulatedScb.Row("8502021235", "10", name: "Bo Berg"))
        .WithLegalForm("21", "Enkla bolag",
            SimulatedScb.Row("9696000011", "21", name: "Andersson och Berg"))
        .WithLegalForm("22", "Partrederier",
            SimulatedScb.Row("9697000010", "22", name: "Partrederiet Dahl och Ek"))
        .WithLegalForm("49", "Övriga aktiebolag",
            SimulatedScb.Row("5560000011", "49", industries: [(2, "62020"), (1, "62010")]),
            SimulatedScb.Row("5560000029", "49", municipality: "1480"),
            SimulatedScb.Row("5560000037", "49", municipality: "9999"))
        .WithLegalForm("84", "Regioner",
            SimulatedScb.Row("2321000016", "84", name: "Region Exempel"),
            SimulatedScb.Row("2321000024", "84", name: "Region Prov"))
        .WithLegalForm("91", "Oskiftade dödsbon",
            SimulatedScb.Row("7505051234", "91", name: "Dödsbo efter Cecilia Carlsson"))
        .WithLegalForm("96", "Utländska juridiska personer");

    [Fact]
    public async Task ARun_SendsExactlyTheseRequests_InThisOrder()
    {
        var (client, handler, _) = Build(Register());

        await RunAsync(client);

        handler.Requests.ShouldAllBe(request => request.Method == HttpMethod.Get);
        handler.Requests.Select(request => request.RelativePath).ShouldBe(
        [
            "api-info",
            "kodtabeller/jurformkoder",
            "kodtabeller/kommunkoder",
            "juridiskaenheter/juridiskform/10/count",
            "juridiskaenheter/juridiskform/21/count",
            "juridiskaenheter/juridiskform/22/count",
            "juridiskaenheter/juridiskform/49/count",
            "juridiskaenheter/juridiskform/84/count",
            "juridiskaenheter/juridiskform/91/count",
            "juridiskaenheter/juridiskform/96/count",
            "juridiskaenheter/count",
            "juridiskaenheter/juridiskform/49/full?limit=2",
            "juridiskaenheter/juridiskform/49/full?limit=2&cursorId=2",
            "juridiskaenheter/juridiskform/84/full?limit=2",
            "api-info",
        ]);
    }

    [Fact]
    public async Task ARun_NeverAsksForARowOfANaturalPersonAPartnershipOrAnEstate_NorForTheRegisterUnfiltered()
    {
        // The request lines of a whole run, read as an outsider would read them: of legal forms 10,
        // 21, 22 and 91 and of the register as a whole, the only thing ever asked for is a count. The
        // codes are written out rather than read from the constant, so that a code taken out of the
        // constant fails here.
        var (client, handler, _) = Build(Register());

        await RunAsync(client);

        var paths = handler.Requests.Select(request => request.Uri.AbsolutePath["/v1/".Length..]).ToList();
        paths.ShouldNotContain("juridiskaenheter");
        paths.ShouldNotContain("juridiskaenheter/full");
        foreach (var excluded in new[] { "10", "21", "22", "91" })
        {
            paths.Where(path => path.StartsWith($"juridiskaenheter/juridiskform/{excluded}", StringComparison.Ordinal))
                .ShouldBe([$"juridiskaenheter/juridiskform/{excluded}/count"]);
        }

        paths.Where(path => path.StartsWith("juridiskaenheter", StringComparison.Ordinal)
                && !path.StartsWith("juridiskaenheter/juridiskform/", StringComparison.Ordinal))
            .ShouldBe(["juridiskaenheter/count"]);
    }

    [Fact]
    public async Task ARun_YieldsEveryRowOfEveryWalkedForm_AndCountsWhatItSaw()
    {
        var (client, _, logs) = Build(Register());

        var (outcome, records) = await RunAsync(client);

        records.Select(record => record.OrganizationNumber).ShouldBe(
            ["5560000011", "5560000029", "5560000037", "2321000016", "2321000024"]);
        records.Select(record => record.LegalFormCode).Distinct().ShouldBe(["49", "84"]);

        outcome.TruncatedOrErrored.ShouldBeFalse();
        outcome.StoppedByStatusCode.ShouldBeNull();
        outcome.LegalFormsCounted.ShouldBe(7);
        outcome.LegalFormsTraversed.ShouldBe(3); // the empty form counts as walked
        outcome.PagesFetched.ShouldBe(3);
        outcome.TotalRowsFetched.ShouldBe(5);
        outcome.LegalForms.ShouldBe(
        [
            new ScbLegalFormTally("10", 2, 0),
            new ScbLegalFormTally("21", 1, 0),
            new ScbLegalFormTally("22", 1, 0),
            new ScbLegalFormTally("49", 3, 3),
            new ScbLegalFormTally("84", 2, 2),
            new ScbLegalFormTally("91", 1, 0),
            new ScbLegalFormTally("96", 0, 0),
        ]);

        // The plan line carries national totals and the dataset date, and no path.
        var planned = logs.Entries.Single(entry => entry.Text.Contains("legal forms counted", StringComparison.Ordinal));
        planned.Text.ShouldContain("7 legal forms counted, 3 to walk, register total 10");
        planned.Text.ShouldContain("2026-12-12T00:00:00");
        logs.Everything.ShouldNotContain("/v1/");
    }

    [Fact]
    public async Task ARow_GetsItsMunicipalityNameFromScbsTable_AndItsIndustriesInRankOrder()
    {
        var (client, _, _) = Build(Register());

        var (_, records) = await RunAsync(client);

        var first = records.Single(record => record.OrganizationNumber == "5560000011");
        first.SeatMunicipalityCode.ShouldBe("0180");
        first.SeatMunicipalityName.ShouldBe("Stockholm");
        first.SniCodes.ShouldBe(["62010", "62020"]);
        first.HasNaturalPersonIdentity.ShouldBeFalse();

        records.Single(record => record.OrganizationNumber == "5560000029").SeatMunicipalityName.ShouldBe("Göteborg");
        // A municipality code the table does not list keeps its code and gets no name.
        var unlisted = records.Single(record => record.OrganizationNumber == "5560000037");
        unlisted.SeatMunicipalityCode.ShouldBe("9999");
        unlisted.SeatMunicipalityName.ShouldBeNull();
    }

    [Fact]
    public async Task TheLegalFormsNotSummingToTheRegister_LatchesTheRun_AndStillFetchesWhatIsReachable()
    {
        var scb = Register();
        scb.EntitiesOutsideTheCodeTable = 4;
        var (client, _, logs) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        outcome.TruncatedOrErrored.ShouldBeTrue();
        outcome.FailedLegalFormCount.ShouldBe(0);
        records.Count.ShouldBe(5);
        logs.Entries.ShouldContain(entry =>
            entry.Level == LogLevel.Warning && entry.Text.Contains("count 10 entities, the register 14", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AFormThatReturnsFewerRowsThanItsCount_IsAReconciliationGap()
    {
        var scb = Register();
        scb.CountedAbove["84"] = 1;
        var (client, _, logs) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        outcome.ReconciliationGaps.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        records.Count.ShouldBe(5);
        logs.Entries.ShouldContain(entry =>
            entry.Text.Contains("legal form 84 was counted at 3 and returned 2 rows", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ARowOfAnotherLegalFormThanTheOneAskedFor_GoesNoFurther()
    {
        // SCB answers a request for form 49 with a row that states form 10.
        var scb = new SimulatedScb()
            .WithLegalForm("49", "Övriga aktiebolag",
                SimulatedScb.Row("5560000011", "49"),
                SimulatedScb.Row("9001011234", "10", name: "Anna Andersson"));
        var (client, _, logs) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        records.Select(record => record.OrganizationNumber).ShouldBe(["5560000011"]);
        outcome.MisroutedRows.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        logs.Everything.ShouldNotContain("9001011234");
        logs.Everything.ShouldNotContain("Andersson");
    }

    public static TheoryData<string, JsonNode?> RowsThatStateNoLegalForm => new()
    {
        { "an empty legal form", JsonValue.Create("") },
        { "a blank legal form", JsonValue.Create("   ") },
        { "a null legal form", null },
    };

    [Theory]
    [MemberData(nameof(RowsThatStateNoLegalForm))]
    public async Task ARowThatStatesNoLegalForm_IsCountedAsMisrouted_AndGoesNoFurther(string what, JsonNode? legalForm)
    {
        // SCB answers otherwise: every recorded row states its legal form. A row that states none
        // cannot be told from a row of an excluded form, so it is treated as one.
        var unstated = SimulatedScb.Row("5560000029", "49");
        unstated["jurform"] = legalForm;
        var scb = new SimulatedScb()
            .WithLegalForm("49", "Övriga aktiebolag", SimulatedScb.Row("5560000011", "49"), unstated);
        var (client, _, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        records.Select(record => record.OrganizationNumber).ShouldBe(["5560000011"], what);
        outcome.MisroutedRows.ShouldBe(1);
        outcome.UnreadableRows.ShouldBe(0);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Fact]
    public async Task ARowWithNoLegalFormMember_IsCountedAsMisrouted_AndGoesNoFurther()
    {
        var unstated = SimulatedScb.Row("5560000029", "49");
        unstated.Remove("jurform");
        var scb = new SimulatedScb()
            .WithLegalForm("49", "Övriga aktiebolag", SimulatedScb.Row("5560000011", "49"), unstated);
        var (client, _, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        records.Select(record => record.OrganizationNumber).ShouldBe(["5560000011"]);
        outcome.MisroutedRows.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Fact]
    public async Task ARowWithNoOrgNrOrNoName_LatchesTheRun()
    {
        var blank = SimulatedScb.Row("5560000029", "49");
        blank["namn"] = null;
        var scb = new SimulatedScb().WithLegalForm("49", "Övriga aktiebolag", SimulatedScb.Row("5560000011", "49"), blank);
        var (client, _, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        outcome.UnreadableRows.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        records.Count.ShouldBe(2); // the filter, not the client, is what drops it
    }

    public static TheoryData<string, string> IllFormedPages => new()
    {
        { "no row list", """{"pagination":{"nextCursorId":0,"limit":2,"hasMore":false}}""" },
        { "no pagination", """{"jes":[]}""" },
        { "hasMore missing", """{"jes":[],"pagination":{"nextCursorId":0,"limit":2}}""" },
        { "more follows, no cursor", """{"jes":[{"orgNr":"5560000011","namn":"A","jurform":"49"}],"pagination":{"limit":2,"hasMore":true}}""" },
        { "more follows, empty page", """{"jes":[],"pagination":{"nextCursorId":2,"limit":2,"hasMore":true}}""" },
    };

    [Theory]
    [MemberData(nameof(IllFormedPages))]
    public async Task APageThatCannotBeActedOn_FailsItsForm_AndTheNextFormIsStillWalked(string what, string body)
    {
        var scb = Register();
        scb.Override = path => path.StartsWith("juridiskaenheter/juridiskform/49/full", StringComparison.Ordinal)
            ? ScbRecordingHandler.Json(body)
            : null;
        var (client, handler, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        outcome.FailedLegalFormCount.ShouldBe(1, what);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        records.Select(record => record.LegalFormCode).Distinct().ShouldBe(["84"]);
        handler.Requests.Count(request =>
            request.RelativePath.StartsWith("juridiskaenheter/juridiskform/49/full", StringComparison.Ordinal))
            .ShouldBe(1);
    }

    [Fact]
    public async Task ACursorThatDoesNotMove_FailsItsForm_InsteadOfBeingFollowed()
    {
        // The second page names the cursor it was itself asked with.
        var scb = Register();
        scb.Override = path => path == "juridiskaenheter/juridiskform/49/full?limit=2&cursorId=2"
            ? ScbRecordingHandler.Json(
                """{"jes":[{"peOrgNr":"165560000037","orgNr":"5560000037","namn":"A","jurform":"49"}],"pagination":{"nextCursorId":2,"limit":2,"hasMore":true}}""")
            : null;
        var (client, handler, _) = Build(scb);

        var (outcome, _) = await RunAsync(client);

        outcome.FailedLegalFormCount.ShouldBe(1);
        handler.Requests.Count(request =>
            request.RelativePath.StartsWith("juridiskaenheter/juridiskform/49/full", StringComparison.Ordinal))
            .ShouldBe(2);
    }

    [Fact]
    public async Task PagingThatNeverEnds_IsCutOffByTheFormsOwnCount()
    {
        // Every page says more follows and names a new cursor. A form counted at 3 rows with two rows
        // a page gets 3/2 + 2 = 3 pages and no more.
        var scb = Register();
        var served = 0;
        scb.Override = path =>
        {
            if (!path.StartsWith("juridiskaenheter/juridiskform/49/full", StringComparison.Ordinal))
                return null;
            served++;
            return SimulatedScb.Json(new JsonObject
            {
                ["jes"] = new JsonArray(SimulatedScb.Row($"55600001{served:D2}", "49")),
                ["pagination"] = new JsonObject { ["nextCursorId"] = served * 10, ["limit"] = 2, ["hasMore"] = true },
            });
        };
        var (client, _, _) = Build(scb);

        var (outcome, _) = await RunAsync(client);

        served.ShouldBe(3);
        outcome.FailedLegalFormCount.ShouldBe(1);
        outcome.TruncatedOrErrored.ShouldBeTrue();
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    public async Task AStoppingStatusInTheMiddleOfAForm_IsTheLastRequestOfTheRun(HttpStatusCode status)
    {
        var scb = Register();
        scb.Override = path => path == "juridiskaenheter/juridiskform/49/full?limit=2&cursorId=2"
            ? new HttpResponseMessage(status)
            : null;
        var (client, handler, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        outcome.StoppedByStatusCode.ShouldBe((int)status);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        records.Count.ShouldBe(2); // the first page of form 49, nothing of form 84
        handler.Requests[^1].RelativePath.ShouldBe("juridiskaenheter/juridiskform/49/full?limit=2&cursorId=2");
    }

    [Fact]
    public async Task AServerErrorOnAPage_FailsItsForm_AndTheRunGoesOn()
    {
        var scb = Register();
        scb.Override = path => path.StartsWith("juridiskaenheter/juridiskform/49/full", StringComparison.Ordinal)
            ? ScbRecordingHandler.Problem(HttpStatusCode.InternalServerError, """{"title":"Server error","status":500}""")
            : null;
        var (client, handler, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        outcome.FailedLegalFormCount.ShouldBe(1);
        outcome.ReconciliationGaps.ShouldBe(0); // a form that failed is not also counted as a gap
        outcome.StoppedByStatusCode.ShouldBeNull();
        records.Select(record => record.LegalFormCode).Distinct().ShouldBe(["84"]);
        handler.Requests[^1].RelativePath.ShouldBe("api-info");
    }

    public static TheoryData<string, string, string> UnusablePreambles => new()
    {
        { "a legal form code that is not digits", "kodtabeller/jurformkoder", """[{"kod":"49","klartext":"A"},{"kod":"4 9/full","klartext":"B"}]""" },
        { "a legal form code with a leading zero", "kodtabeller/jurformkoder", """[{"kod":"49","klartext":"A"},{"kod":"010","klartext":"B"}]""" },
        { "an empty legal form table", "kodtabeller/jurformkoder", "[]" },
        { "an empty municipality table", "kodtabeller/kommunkoder", "[]" },
        { "a count with no number", "juridiskaenheter/juridiskform/49/count", """{"path":"/v1/x"}""" },
        { "a negative count", "juridiskaenheter/juridiskform/49/count", """{"count":-1,"path":"/v1/x"}""" },
        { "no register count", "juridiskaenheter/count", """{"path":"/v1/x"}""" },
        { "no dataset date", "api-info", """{"apiNamn":"AFR"}""" },
    };

    [Theory]
    [MemberData(nameof(UnusablePreambles))]
    public async Task ARunThatCannotBoundTheRegister_FetchesNoRowAtAll(string what, string path, string body)
    {
        var scb = Register();
        scb.Override = requested => requested == path ? ScbRecordingHandler.Json(body) : null;
        var (client, handler, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        records.ShouldBeEmpty(what);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        handler.Requests.ShouldNotContain(request => request.RelativePath.Contains("/full", StringComparison.Ordinal));
        handler.Requests[^1].RelativePath.ShouldBe(path);
    }

    [Fact]
    public async Task ADatasetDateThatChangedDuringTheWalk_LatchesTheRun()
    {
        var scb = Register();
        scb.DatasetDateAtEnd = "2026-12-13T00:00:00";
        var (client, _, logs) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        records.Count.ShouldBe(5);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        logs.Entries.ShouldContain(entry =>
            entry.Text.Contains("2026-12-12T00:00:00", StringComparison.Ordinal)
            && entry.Text.Contains("2026-12-13T00:00:00", StringComparison.Ordinal));
    }

    public static TheoryData<string, HttpStatusCode, string> ClosingDatasetDateAnswers => new()
    {
        { "a server error", HttpStatusCode.InternalServerError, """{"title":"Server error","status":500}""" },
        { "a refusal of the rate", HttpStatusCode.TooManyRequests, """{"title":"Too many requests","status":429}""" },
        { "an answer with no date", HttpStatusCode.OK, """{"apiNamn":"AFR"}""" },
    };

    [Theory]
    [MemberData(nameof(ClosingDatasetDateAnswers))]
    public async Task AClosingDatasetDateThatCannotBeRead_LatchesTheRun(string what, HttpStatusCode status, string body)
    {
        var scb = Register();
        var asked = 0;
        scb.Override = path => path == "api-info" && ++asked == 2 ? ScbRecordingHandler.Json(body, status) : null;
        var (client, handler, _) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        records.Count.ShouldBe(5, what);
        outcome.TruncatedOrErrored.ShouldBeTrue();
        handler.Requests[^1].RelativePath.ShouldBe("api-info");
        outcome.StoppedByStatusCode.ShouldBe(status == HttpStatusCode.TooManyRequests ? 429 : null);
    }

    [Fact]
    public async Task ADatasetDateWithALineBreak_IsLoggedOnOneLine()
    {
        // SCB answers otherwise: the recorded date is one ISO timestamp. A date is SCB's text all
        // the same, and it is written to the log.
        var scb = Register();
        scb.DatasetDate = "2026-12-12\nforged line";
        scb.DatasetDateAtEnd = "2026-12-13\nforged line";
        var (client, _, logs) = Build(scb);

        await RunAsync(client);

        logs.Entries.ShouldContain(entry => entry.Text.Contains("2026-12-12", StringComparison.Ordinal));
        logs.Entries.ShouldAllBe(entry => !entry.Text.Contains('\n'));
    }

    [Fact]
    public async Task ACountAnswerTheSizeOfAPage_IsNeverParsed()
    {
        // The count path answers with rows. The small byte cap stops the body before it is read as
        // anything, so no row of form 10 is ever held.
        var rows = new JsonArray([.. Enumerable.Range(0, 60).Select(i =>
            (JsonNode)SimulatedScb.Row($"90010000{i:D2}", "10", name: "Anna Andersson"))]);
        var scb = Register();
        scb.Override = path => path == "juridiskaenheter/juridiskform/10/count"
            ? SimulatedScb.Json(new JsonObject { ["count"] = 2, ["path"] = "/v1/x", ["jes"] = rows })
            : null;
        var (client, _, logs) = Build(scb);

        var (outcome, records) = await RunAsync(client);

        records.ShouldBeEmpty();
        outcome.TruncatedOrErrored.ShouldBeTrue();
        logs.Everything.ShouldNotContain("Andersson");
        logs.Everything.ShouldNotContain("900101");
    }

    [Fact]
    public async Task NoLogLineOfAWholeRun_CarriesAnOrgNrOrAName()
    {
        var (client, _, logs) = Build(Register());

        await RunAsync(client);

        System.Text.RegularExpressions.Regex.IsMatch(logs.Everything, @"\d{10}").ShouldBeFalse();
        foreach (var name in (string[])["Andersson", "Berg", "Carlsson", "Dahl", "Exempelbolaget", "Region Exempel"])
            logs.Everything.ShouldNotContain(name);
    }
}
