using Jobbliggaren.Application.JobAds;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.JobAds.Queries.GetPublicJobAd;
using Jobbliggaren.Application.JobAds.Queries.GetTaxonomyTree;
using Jobbliggaren.Application.JobAds.Requirements;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobAds;
using Jobbliggaren.Infrastructure.JobAds.Requirements;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.TestSupport;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.JobAds.Queries.GetPublicJobAd;

// CA2012: NSubstitute stubs and receive-checks on a ValueTask-returning port member are the
// library's own idiom (the same waiver as TaxonomyQueryHandlersTests and DeriveOccupationCodesQueryHandlerTests).
#pragma warning disable CA2012

/// <summary>
/// The anonymous detail read (ADR 0160). Premises come from the production factories: an imported
/// ad through <c>JobAd.Import</c>, a never-imported one through <c>JobAd.Create</c> (what
/// <c>POST /api/v1/job-ads</c> calls), and lifecycle changes through <c>Archive</c>/<c>Erase</c>.
/// The taxonomy port is a substitute that keeps the real adapter's contract (one row per asked id,
/// in input order, a null label for an id the snapshot does not know, never a throw).
/// </summary>
public class GetPublicJobAdQueryHandlerTests
{
    private static readonly FakeDateTimeProvider Clock = FakeDateTimeProvider.Default;
    private static readonly JobAdRequirementRuleSet RequirementRules = JobAdRequirementRuleSetLoader.Load();

    /// <summary>What the snapshot knows in these tests. Three different names, so a swapped member fails.</summary>
    private static readonly Dictionary<string, string> SnapshotNames = new(StringComparer.Ordinal)
    {
        ["mun_sthlm"] = "Stockholm",
        ["reg_ab"] = "Stockholms län",
        ["grp_dev"] = "Mjukvaru- och systemutvecklare m.fl.",
    };

    private static readonly string[] AllThreeIds = ["mun_sthlm", "reg_ab", "grp_dev"];
    private static readonly string[] RegionIdOnly = ["reg_ab"];
    private static readonly string[] GroupIdOnly = ["grp_dev"];

    private readonly ITaxonomyReadModel _taxonomy = Substitute.For<ITaxonomyReadModel>();

    public GetPublicJobAdQueryHandlerTests()
    {
        _taxonomy.ResolveLabelsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call => new ValueTask<IReadOnlyList<TaxonomyLabelDto>>(
                call.Arg<IReadOnlyList<string>>()
                    .Select(id => new TaxonomyLabelDto(id, SnapshotNames.GetValueOrDefault(id)))
                    .ToList()));
    }

    private static JobAd Import(
        DateTimeOffset publishedAt, DateTimeOffset? expiresAt, JobAdFacets? facets = null, string? applicationUrl = null,
        string description = "Vi söker en backend-utvecklare.")
    {
        var externalId = TestIds.ExternalId();
        var payload = $"{{\"id\":\"{externalId}\"}}";
        return JobAd.Import(
            title: "Backend-utvecklare",
            company: Company.Create("Klarna").Value,
            description: description,
            url: "https://arbetsformedlingen.se/platsbanken/annonser/1",
            external: ExternalReference.Create(JobSource.Platsbanken, externalId).Value,
            rawPayload: payload,
            facets: facets ?? TestFacets.None,
            declaredContacts: [],
            publishedAt: publishedAt,
            expiresAt: expiresAt,
            clock: Clock,
            applicationUrl: applicationUrl is null ? null : ApplicationUrl.FromSource(applicationUrl).ShouldNotBeNull(),
            extractTerms: TestKeywordExtraction.None).Value;
    }

    /// <summary>Saves the ad, then applies an optional lifecycle change to the saved row, as production does.</summary>
    private static async Task<Guid> SeedAsync(AppDbContext db, JobAd jobAd, Func<JobAd, bool>? then = null)
    {
        db.JobAds.Add(jobAd);
        await db.SaveChangesAsync(CancellationToken.None);
        if (then is not null)
        {
            then(jobAd).ShouldBeTrue();
            await db.SaveChangesAsync(CancellationToken.None);
        }
        db.ChangeTracker.Clear();
        return jobAd.Id.Value;
    }

    private ValueTask<Domain.Common.Result<PublicJobAdDto>> HandleAsync(
        AppDbContext db, Guid id, JobAdRequirementRuleSet? rules = null, ILogger<GetPublicJobAdQueryHandler>? logger = null) =>
        new GetPublicJobAdQueryHandler(
                db, _taxonomy, rules ?? RequirementRules, Clock, logger ?? NullLogger<GetPublicJobAdQueryHandler>.Instance)
            .Handle(new GetPublicJobAdQuery(id), CancellationToken.None);

    private ValueTask<IReadOnlyList<TaxonomyLabelDto>> ThePortWasNotAskedAsync() =>
        _taxonomy.DidNotReceive().ResolveLabelsAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>());

    [Fact]
    public async Task Handle_ListedAd_ReturnsTheAdWithItsConceptIdsAndTheKommunLanAndGroupNames()
    {
        await using var db = TestAppDbContextFactory.Create();
        var publishedAt = Clock.UtcNow.AddDays(-2);
        var expiresAt = Clock.UtcNow.AddDays(20);
        var id = await SeedAsync(db, Import(publishedAt, expiresAt, TestFacets.From(
            occupationGroup: "grp_dev", municipality: "mun_sthlm", region: "reg_ab",
            employmentType: "et_fast", worktimeExtent: "wt_full", organizationNumber: "5560000000")));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldBe(new PublicJobAdDto(
            Id: id,
            Title: "Backend-utvecklare",
            CompanyName: "Klarna",
            Description: "Vi söker en backend-utvecklare.",
            Url: "https://arbetsformedlingen.se/platsbanken/annonser/1",
            ApplicationUrl: null,
            PublishedAt: publishedAt,
            ExpiresAt: expiresAt,
            MunicipalityConceptId: "mun_sthlm",
            MunicipalityName: "Stockholm",
            RegionConceptId: "reg_ab",
            RegionName: "Stockholms län",
            OccupationGroupConceptId: "grp_dev",
            OccupationGroupName: "Mjukvaru- och systemutvecklare m.fl.",
            EmploymentTypeConceptId: "et_fast",
            WorktimeExtentConceptId: "wt_full",
            RequirementQuotes: null));
        await _taxonomy.Received(1).ResolveLabelsAsync(
            Arg.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(AllThreeIds)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ListedAdWithAnEmployerApplicationPage_CarriesIt()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            applicationUrl: "https://jobb.example.se/ansok/123"));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ApplicationUrl.ShouldBe("https://jobb.example.se/ansok/123");
    }

    [Theory]
    [InlineData("https://jobb.example.se/ansok?tel=0701234567")]
    [InlineData("https://www.linkedin.com/in/someone")]
    [InlineData("https://bit.ly/abc")]
    public async Task Handle_ListedAdWhoseApplicationLinkIsAContactChannel_CarriesNoLink(string applicationUrl)
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            applicationUrl: applicationUrl));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue("the ad itself is still listed; only the link stays off the public page");
        result.Value.ApplicationUrl.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ListedAdThatStatesRequirementsAndMerits_QuotesThem()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            TestFacets.From(occupationGroup: "grp_dev"),
            description: "Vi bygger appar.\n\nKrav\n- Vana av C# och SQL\n- God svenska i tal\n\nVana av React är meriterande."));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        var quotes = result.Value.RequirementQuotes.ShouldNotBeNull();
        quotes.Required.ShouldBe(["Vana av C# och SQL", "God svenska i tal"]);
        quotes.Merits.ShouldBe(["Vana av React är meriterande."]);
    }

    [Fact]
    public async Task Handle_ListedAdInAGroupWhoseAdsCanDescribeTheAssistedPerson_CarriesNoQuotes()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            TestFacets.From(occupationGroup: "sq3e_WVv_Fjd"), description: "Körkort B krävs."));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue("the ad itself is still listed; only the section is withheld");
        result.Value.Description.ShouldBe("Körkort B krävs.");
        result.Value.RequirementQuotes.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ListedAdWithAContactDetailInARequirement_DropsThatQuoteAndKeepsItsNeighbours()
    {
        // Import scrubs the address, so what the row holds, and the gate meets, is the scrub's marker. A detail the
        // scrub did not know is covered in PublicRequirementQuotesTests.
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            TestFacets.From(occupationGroup: "grp_dev"),
            description: "Vana av C# krävs. Intyg krävs, mejla till chef@example.com. God svenska krävs."));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.Description.ShouldContain("Intyg krävs");
        result.Value.RequirementQuotes.ShouldNotBeNull().Required.ShouldBe(["Vana av C# krävs.", "God svenska krävs."]);
    }

    [Fact]
    public async Task Handle_ListedAdWithoutAnOccupationGroup_CarriesNoQuotes()
    {
        // Nothing says such an ad is not one of the withheld groups (ADR 0213).
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20), description: "Körkort B krävs."));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.OccupationGroupConceptId.ShouldBeNull();
        result.Value.Description.ShouldBe("Körkort B krävs.");
        result.Value.RequirementQuotes.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_WhenReadingTheQuotesFaults_ServesTheAdWithoutThemAndLogsNoneOfItsText()
    {
        // The loader refuses a rule set like this one, so no input is known that faults the reader in production. The
        // broken set stands in for a fault nobody has found, and pins what the page then gets.
        const string description = "Vana av C# krävs. Det är t.ex. bra med SQL.";
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            TestFacets.From(occupationGroup: "grp_dev"), description: description));
        (await HandleAsync(db, id)).Value.RequirementQuotes.ShouldNotBeNull("the control case");
        var logger = new CapturingLogger<GetPublicJobAdQueryHandler>();

        var result = await HandleAsync(db, id, RequirementRules with { Abbreviations = null! }, logger);

        result.IsSuccess.ShouldBeTrue("a fault in the section must never cost the page");
        result.Value.Description.ShouldBe(description);
        result.Value.RequirementQuotes.ShouldBeNull();
        var line = logger.Records.ShouldHaveSingleItem();
        line.Level.ShouldBe(LogLevel.Warning);
        line.Message.ShouldContain(id.ToString());
        line.Message.ShouldContain(nameof(NullReferenceException));
        line.Message.ShouldNotContain("krävs");
    }

    [Fact]
    public async Task Handle_ListedAdWithNothingToQuote_CarriesNoQuotes()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            TestFacets.From(occupationGroup: "grp_dev"),
            description: "Vi bygger appar. Ingen tidigare erfarenhet krävs."));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.RequirementQuotes.ShouldBeNull("null, never an object with two empty lists");
    }

    [Fact]
    public async Task Handle_ListedAdWithAGroupIdTheSnapshotDoesNotKnow_LeavesTheGroupNameNullAndKeepsTheId()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            TestFacets.From(occupationGroup: "grp_drifted", municipality: "mun_sthlm")));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.OccupationGroupConceptId.ShouldBe("grp_drifted");
        result.Value.OccupationGroupName.ShouldBeNull();
        result.Value.MunicipalityName.ShouldBe("Stockholm");
    }

    [Fact]
    public async Task Handle_ListedAdWithOnlyAGroup_AsksThePortForThatIdAlone()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), null, TestFacets.From(occupationGroup: "grp_dev")));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.OccupationGroupName.ShouldBe("Mjukvaru- och systemutvecklare m.fl.");
        result.Value.MunicipalityName.ShouldBeNull();
        await _taxonomy.Received(1).ResolveLabelsAsync(
            Arg.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(GroupIdOnly)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ListedAdWithAKommunIdTheSnapshotDoesNotKnow_LeavesThatNameNullAndKeepsTheOther()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
            TestFacets.From(municipality: "mun_drifted", region: "reg_ab")));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.MunicipalityConceptId.ShouldBe("mun_drifted");
        result.Value.MunicipalityName.ShouldBeNull();
        result.Value.RegionName.ShouldBe("Stockholms län");
    }

    [Fact]
    public async Task Handle_ListedAdWithOnlyALan_AsksThePortForThatIdAlone()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), null, TestFacets.From(region: "reg_ab")));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.MunicipalityName.ShouldBeNull();
        result.Value.RegionName.ShouldBe("Stockholms län");
        await _taxonomy.Received(1).ResolveLabelsAsync(
            Arg.Is<IReadOnlyList<string>>(ids => ids.SequenceEqual(RegionIdOnly)),
            Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Handle_ListedAdWithoutAnyTaxonomyId_DoesNotAskThePort()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20)));

        var result = await HandleAsync(db, id);

        result.IsSuccess.ShouldBeTrue();
        result.Value.MunicipalityName.ShouldBeNull();
        result.Value.RegionName.ShouldBeNull();
        await ThePortWasNotAskedAsync();
    }

    [Fact]
    public async Task Handle_UnknownId_ReturnsNotFound()
    {
        await using var db = TestAppDbContextFactory.Create();

        var result = await HandleAsync(db, Guid.NewGuid());

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(JobAdErrors.NotFound);
        await ThePortWasNotAskedAsync();
    }

    [Fact]
    public async Task Handle_WhenTheReadThrows_LetsTheExceptionThrough()
    {
        // The read throws because the context is disposed.
        var db = TestAppDbContextFactory.Create();
        await db.DisposeAsync();

        await Should.ThrowAsync<ObjectDisposedException>(async () => await HandleAsync(db, Guid.NewGuid()));
    }

    [Fact]
    public async Task Handle_AdNeverImported_ReturnsTheUnknownIdAnswer()
    {
        // JobAd.Create accepts any source: POST /api/v1/job-ads can store Source=Platsbanken with no
        // External. Such a row must not be published, and must not be told apart from a missing one.
        await using var db = TestAppDbContextFactory.Create();
        var manual = JobAd.Create(
            "Backend-utvecklare", Company.Create("Klarna").Value, "Text som någon skrev själv.",
            "https://example.com/jobb/1", JobSource.Platsbanken, Clock.UtcNow.AddDays(-1), null, Clock).Value;
        var id = await SeedAsync(db, manual);

        var result = await HandleAsync(db, id);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(JobAdErrors.NotFound);
        await ThePortWasNotAskedAsync();
    }

    [Fact]
    public async Task Handle_ErasedAd_ReturnsGone()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-2), null,
            TestFacets.From(municipality: "mun_sthlm", region: "reg_ab")), ad => ad.Erase(Clock).IsSuccess);

        var result = await HandleAsync(db, id);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(JobAdErrors.Gone);
        await ThePortWasNotAskedAsync();
    }

    [Fact]
    public async Task Handle_ArchivedAd_ReturnsTheSameGoneAsAnErasedOne()
    {
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(
            db, Import(Clock.UtcNow.AddDays(-2), Clock.UtcNow.AddDays(20),
                TestFacets.From(municipality: "mun_sthlm", region: "reg_ab")), ad => ad.Archive(Clock).IsSuccess);

        var result = await HandleAsync(db, id);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(JobAdErrors.Gone,
            "an ended ad answers exactly like an erased one, so the public surface never shows which "
            + "ads someone asked to have erased.");
        await ThePortWasNotAskedAsync();
    }

    [Fact]
    public async Task Handle_ActiveAdPastItsDeadline_ReturnsGone()
    {
        // The clock, not a writer, makes this state: the ad is still Active until ExpireJobAdsJob runs.
        await using var db = TestAppDbContextFactory.Create();
        var id = await SeedAsync(db, Import(Clock.UtcNow.AddDays(-10), Clock.UtcNow.AddDays(-1),
            TestFacets.From(municipality: "mun_sthlm", region: "reg_ab")));

        var result = await HandleAsync(db, id);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(JobAdErrors.Gone);
        await ThePortWasNotAskedAsync();
    }
}
#pragma warning restore CA2012
