using Jobbliggaren.Api.IntegrationTests.Helpers;
using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Sessions;
using Jobbliggaren.Api.IntegrationTests.Taxonomy;
using Jobbliggaren.Application.Matching.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.OccupationDerivation;

/// <summary>
/// #2418, ADR 0202: a real DOCX through the real extractor and segmenter, and the
/// real deriver over the seeded snapshot. Every field is invented. Each group is read from
/// <see cref="OccupationNameOracle"/> by the occupation name, so a snapshot that renames or drops the name
/// fails here by name.
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class OccupationDerivationSourcesIntegrationTests : IAsyncLifetime
{
    private const string Role = "Receptionist";

    private const string Employer = "Exempel Frisör & Skönhet AB";

    private const string EmployerLine = "Exempel Frisör & Skönhet AB, Göteborg";

    private static readonly FakeDateTimeProvider Clock =
        new(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

    private readonly SharedPostgresFixture _postgres;
    private string _connectionString = string.Empty;
    private ServiceProvider _provider = default!;
    private OccupationNameOracle.Expected _oracle = default!;

    public OccupationDerivationSourcesIntegrationTests(SharedPostgresFixture postgres) => _postgres = postgres;

    public async ValueTask InitializeAsync()
    {
        _connectionString = await _postgres.CreateDatabaseAsync();

        var services = new ServiceCollection();
        services.AddDbContext<AppDbContext>(options =>
            options
                .UseNpgsql(_connectionString,
                    npgsql => npgsql.MigrationsAssembly(typeof(AppDbContext).Assembly.FullName))
                .UseSnakeCaseNamingConvention()
                .ConfigureWarnings(warnings => warnings.Log(CoreEventId.ManyServiceProvidersCreatedWarning)));
        _provider = services.BuildServiceProvider();

        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns("Test");
        await new TaxonomySnapshotSeeder(
                _provider.GetRequiredService<IServiceScopeFactory>(), env,
                Microsoft.Extensions.Logging.Abstractions.NullLogger<TaxonomySnapshotSeeder>.Instance)
            .StartAsync(CancellationToken.None);

        _oracle = await OccupationNameOracle.LoadAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _provider.DisposeAsync();
        await _postgres.DropDatabaseAsync(_connectionString);
        GC.SuppressFinalize(this);
    }

    private OccupationCodeDeriver NewDeriver() =>
        new(
            new OccupationNameIndex(
                new TaxonomyReadModel(_provider.GetRequiredService<IServiceScopeFactory>()), OccupationWordsLoader.Load()),
            new LocalTextAnalyzer(new SnowballStemmer()),
            OccupationNameHeadRuleLoader.Load(),
            OccupationTitleFormLoader.Load());

    private string GroupOf(string occupationName)
    {
        var name = _oracle.Names.SingleOrDefault(n => n.NameLabel == occupationName);
        name.ShouldNotBeNull($"the snapshot no longer holds the occupation name \"{occupationName}\"");
        return name.GroupConceptId;
    }

    // A role-first entry line, the shape the segmenter reads into Title and Organization.
    private static byte[] RoleFirstCv() => CvDocxFixtures.BuildDocx(
        "Arbetslivserfarenhet",
        $"{Role}, {Employer}, 2019-2024",
        "Bokade kunder och skötte kassan.",
        "Utbildning",
        "Gymnasieexamen, Exempelskolan, 2012-2015");

    // An employer line beside its period, the shape the segmenter reads into Organization with no Title.
    private static byte[] EmployerLineCv() => CvDocxFixtures.BuildDocx(
        "Arbetslivserfarenhet",
        EmployerLine,
        "2019 - 2024",
        "Bokade kunder och skötte kassan.",
        "Utbildning",
        "Gymnasieexamen, Exempelskolan, 2012-2015");

    private static async Task<CvImportAnalysisResult> AnalyzeAsync(
        OccupationCodeDeriver deriver, byte[] cv, CancellationToken ct)
    {
        var skills = Substitute.For<ISkillResolver>();
        skills.ResolveDetailed(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>()).Returns([]);

        return await new CvImportAnalysis(
                new CvFileReader(NullLogger<CvFileReader>.Instance),
                new HeadingDrivenResumeSegmenter(CvParsingLexiconLoader.Load(), CvPlaceLexiconLoader.Load()),
                deriver, skills, NeverProposedSkillConceptsLoader.Load(),
                new CvParsingLexiconProvider(CvParsingLexiconLoader.Load()))
            .AnalyzeAsync(cv, CvFileKind.Docx, ct);
    }

    [Fact]
    public async Task AnEmployerHoldingAnOccupationWord_ProposesNothing_AndTheRoleIsProposed()
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var employersGroup = GroupOf("Frisör");

        // The premise: fed alone, the employer's name reaches its group, and the parse puts it in Organization.
        (await deriver.DeriveManyAsync([Employer], ct)).Candidates
            .Select(c => c.OccupationGroupConceptId).ShouldContain(employersGroup);
        var result = await AnalyzeAsync(deriver, RoleFirstCv(), ct);
        var entry = result.Content.Experience.ShouldHaveSingleItem();
        entry.Title.ShouldBe(Role);
        entry.Organization.ShouldBe(Employer);

        var proposed = result.OccupationCandidates.Select(c => c.OccupationGroupConceptId).ToList();
        proposed.ShouldContain(GroupOf(Role));
        proposed.ShouldNotContain(employersGroup);
    }

    [Fact]
    public async Task AnEmployerHoldingAnOccupationWord_GetsNoYears_AndTheRoleDoes()
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var employersGroup = GroupOf("Frisör");
        (await deriver.DeriveManyAsync([Employer], ct)).Candidates
            .Select(c => c.OccupationGroupConceptId).ShouldContain(employersGroup);
        var result = await AnalyzeAsync(deriver, RoleFirstCv(), ct);
        result.Content.Experience.ShouldHaveSingleItem().Organization.ShouldBe(Employer);

        var years = await new OccupationExperienceDeriver(deriver, Clock)
            .DeriveApproximateYearsAsync(result.Content.Experience, ct);

        years.ShouldContainKeyAndValue(GroupOf(Role), 5);
        years.ShouldNotContainKey(employersGroup);
    }

    // #2420: a line that writes the employer first gives the role's group and years, never the employer's.
    [Theory]
    [InlineData($"{Employer}, {Role}, 2019-2024")]
    [InlineData($"{EmployerLine}\n{Role}\n2019 - 2024")]
    public async Task AnEmployerWrittenBeforeItsRole_ProposesTheRole_AndGivesItTheYears(string header)
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var cv = CvDocxFixtures.BuildDocx(
            ["Arbetslivserfarenhet", .. header.Split('\n'), "Bokade kunder och skötte kassan."]);

        var result = await AnalyzeAsync(deriver, cv, ct);

        result.Content.Experience.ShouldHaveSingleItem().Title.ShouldBe(Role);
        result.OccupationCandidates.Select(c => c.OccupationGroupConceptId).ShouldBe([GroupOf(Role)]);
        var years = await new OccupationExperienceDeriver(deriver, Clock)
            .DeriveApproximateYearsAsync(result.Content.Experience, ct);
        years.ShouldContainKeyAndValue(GroupOf(Role), 5);
        years.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AnEmployerLineWithNoRole_ProposesNothing_AndGetsNoYears()
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var employersGroup = GroupOf("Frisör");

        (await deriver.DeriveManyAsync([EmployerLine], ct)).Candidates
            .Select(c => c.OccupationGroupConceptId).ShouldContain(employersGroup);
        var result = await AnalyzeAsync(deriver, EmployerLineCv(), ct);
        var entry = result.Content.Experience.ShouldHaveSingleItem();
        entry.Title.ShouldBeNull();
        entry.Organization.ShouldBe(EmployerLine);

        result.OccupationCandidates.Select(c => c.OccupationGroupConceptId).ShouldNotContain(employersGroup);
        var years = await new OccupationExperienceDeriver(deriver, Clock)
            .DeriveApproximateYearsAsync(result.Content.Experience, ct);
        years.ShouldBeEmpty();
    }

    // #2365: a file sets no limit on a line, and the parse keeps one of any length as the title. It is not read,
    // so neither its trades nor an occupation a CV never proposes come out of it.
    [Fact]
    public async Task ALineTooLongToBeATitle_ProposesNothing_AndGetsNoYears()
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var tooLong = "Kyrkvaktmästare och frisör" + string.Concat(Enumerable.Repeat(" med ansvar för kunder", 10));

        (await deriver.DeriveManyAsync([tooLong], ct)).Candidates
            .Select(c => c.OccupationGroupConceptId).ShouldContain(GroupOf("Frisör"));
        var result = await AnalyzeAsync(deriver, CvDocxFixtures.BuildDocx(
            "Arbetslivserfarenhet",
            tooLong, "Exempel AB", "2010 - 2018", "",
            Role, "Exempel AB", "2019 - 2024"), ct);
        result.Content.Experience.Select(e => e.Title).ShouldBe([tooLong, Role]);

        result.OccupationCandidates.Select(c => c.OccupationGroupConceptId).ShouldBe([GroupOf(Role)]);
        var years = await new OccupationExperienceDeriver(deriver, Clock)
            .DeriveApproximateYearsAsync(result.Content.Experience, ct);
        years.Keys.ShouldBe([GroupOf(Role)]);
    }
}
