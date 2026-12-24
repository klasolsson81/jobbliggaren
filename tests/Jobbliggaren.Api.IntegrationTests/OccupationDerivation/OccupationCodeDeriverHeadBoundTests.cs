using Jobbliggaren.Api.IntegrationTests.Infrastructure;
using Jobbliggaren.Api.IntegrationTests.Taxonomy;
using Jobbliggaren.Application.Common.Abstractions.TextAnalysis;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Api.IntegrationTests.OccupationDerivation;

/// <summary>
/// #2367: the stemmed pass admits an occupation name only when the field holds a whole head of it. The
/// real deriver over the seeded snapshot. Every field is invented. Each expected group is read from
/// <see cref="OccupationNameOracle"/> by the occupation name, so a snapshot that renames or drops the
/// name fails here by name.
/// </summary>
[Collection(SharedPostgresFixtureGroup.Name)]
public sealed class OccupationCodeDeriverHeadBoundTests : IAsyncLifetime
{
    private readonly SharedPostgresFixture _postgres;
    private string _connectionString = string.Empty;
    private ServiceProvider _provider = default!;
    private OccupationNameOracle.Expected _oracle = default!;

    public OccupationCodeDeriverHeadBoundTests(SharedPostgresFixture postgres) => _postgres = postgres;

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

    private static LocalTextAnalyzer NewAnalyzer() => new(new SnowballStemmer());

    private OccupationCodeDeriver NewDeriver() =>
        new(
            new OccupationNameIndex(
                new TaxonomyReadModel(_provider.GetRequiredService<IServiceScopeFactory>()), OccupationWordsLoader.Load()),
            NewAnalyzer(),
            OccupationNameHeadRuleLoader.Load(),
            OccupationTitleFormLoader.Load());

    private string GroupOf(string occupationName)
    {
        var name = _oracle.Names.SingleOrDefault(n => n.NameLabel == occupationName);
        name.ShouldNotBeNull($"the snapshot no longer holds the occupation name \"{occupationName}\"");
        return name.GroupConceptId;
    }

    private static readonly LocalTextAnalyzer Analyzer = NewAnalyzer();

    private static readonly OccupationNameHeadRule Rule = OccupationNameHeadRuleLoader.Load();

    private static HashSet<string> LexemesOf(string text) =>
        Analyzer.ToLexemes(text, TextLanguage.Swedish).ToHashSet(StringComparer.Ordinal);

    private static int Overlap(HashSet<string> fieldLexemes, string occupationName) =>
        LexemesOf(occupationName).Count(fieldLexemes.Contains);

    private static bool HoldsAWholeHeadOf(HashSet<string> fieldLexemes, string occupationName) =>
        OccupationCodeDeriver.HoldsAWholeHead(
            fieldLexemes,
            [.. Rule.HeadsOf(occupationName).Select(head => Analyzer.ToLexemes(head, TextLanguage.Swedish))]);

    // The field and the name share a stem that passes the spread gate, and the stem is a qualifier of
    // the name or the tail of its compound. The rows are the shapes of #2367 and of the three name
    // conventions a head reading can get wrong: a qualifier after ": ", an ordinal's colon, and a slash
    // that continues one alternative.
    [Theory]
    [InlineData("Systemutveckling med inriktning mot webb", "Projektledare, social inriktning")]
    [InlineData("Ledande utvecklare", "Ledande montör, el")]
    [InlineData("IT-konsult", "PR-konsult")]
    [InlineData("IT-konsult", "HR-konsult/PA-konsult")]
    [InlineData("Backend-utvecklare", "Devops utvecklare")]
    [InlineData("Sjuksköterska inom akutsjukvård", "ST-läkare, akutsjukvård")]
    [InlineData("Sjuksköterska inom akutsjukvård", "Specialistläkare, akutsjukvård")]
    [InlineData("Exempel Konsult AB", "PR-konsult")]
    [InlineData("Testare av dataspel", "Koordinator: kultur, media, film, dataspel")]
    [InlineData("Avdelning 1", "1:e Fartygsingenjör")]
    [InlineData("Vandrarhem Exempel AB", "Föreståndare camping/stugby/vandrarhem")]
    public async Task AFieldThatSharesAStemButHoldsNoWholeHeadOfTheName_DoesNotReachTheNamesGroup(
        string field, string occupationName)
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var group = GroupOf(occupationName);

        var spread = await deriver.GetGroupSpreadAsync(ct);
        var analyzer = NewAnalyzer();
        var nameLexemes = analyzer.ToLexemes(occupationName, TextLanguage.Swedish).ToHashSet(StringComparer.Ordinal);
        analyzer.ToLexemes(field, TextLanguage.Swedish)
            .Where(nameLexemes.Contains)
            .ShouldContain(
                lexeme => spread.GetValueOrDefault(lexeme) < OccupationCodeDeriver.MaxGroupSpread,
                "the field must share a stem with the name that passes the spread gate, or the row proves nothing");

        var result = await deriver.DeriveAsync(field, ct);

        result.Candidates.Select(c => c.OccupationGroupConceptId).ShouldNotContain(group);
    }

    // The field holds a whole head of the name, and the field is not the name itself. One row per name
    // convention: a qualifier after ", ", alternatives split by "/", the second alternative of a name
    // that has a comma before its slash, a qualifier after ": ", a qualifier in a parenthesis, a head of
    // several words with and without its stop word, and an inflected field.
    [Theory]
    [InlineData("Undersköterska", "Undersköterska, hemtjänst, äldreboende och habilitering")]
    [InlineData("Sjuksköterska inom akutsjukvård", "Sjuksköterska, grundutbildad")]
    [InlineData("Systemutvecklare med inriktning mot webb", "Systemutvecklare/Programmerare")]
    [InlineData("Programmerare på Exempelbolaget", "Systemutvecklare/Programmerare")]
    [InlineData("Gruppledare kundtjänst", "Arbetsledare, kundtjänst/Gruppledare, kundtjänst")]
    [InlineData("Koordinator", "Koordinator: kultur, media, film, dataspel")]
    [InlineData("Skötare", "Skötare (inom psykiatrisk vård)")]
    [InlineData("Lärare i grundskolan", "Lärare i grundskolan, årskurs 1-6")]
    [InlineData("Länsantikvarie i Exempellän", "Länsantikvarie/1:e antikvarie")]
    [InlineData("Lärare grundskolan", "Lärare i grundskolan, årskurs 1-6")]
    [InlineData("sjuksköterskor", "Sjuksköterska, grundutbildad")]
    public async Task AFieldThatHoldsAWholeHeadOfTheName_ReachesTheNamesGroupThroughTheStemmedPass(
        string field, string occupationName)
    {
        var ct = TestContext.Current.CancellationToken;
        var group = GroupOf(occupationName);

        var result = await NewDeriver().DeriveAsync(field, ct);

        var candidate = result.Candidates.SingleOrDefault(c => c.OccupationGroupConceptId == group);
        candidate.ShouldNotBeNull($"\"{field}\" holds a whole head of \"{occupationName}\"");
        candidate.MatchKind.ShouldBe(OccupationMatchKind.StemmedTokenOverlap);
    }

    [Theory]
    [InlineData("Projektledare på Exempelbolaget")]
    public async Task AFieldThatHoldsAWholeHeadButSharesOnlyScatteredStems_IsStillDroppedByTheSpreadGate(string field)
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var spread = await deriver.GetGroupSpreadAsync(ct);
        var fieldLexemes = LexemesOf(field);

        var groupsOfNamesTheSpreadGateAloneDrops = _oracle.Names
            .Where(name =>
            {
                var shared = LexemesOf(name.NameLabel).Where(fieldLexemes.Contains).ToList();
                return shared.Count > 0
                    && shared.TrueForAll(lexeme => spread.GetValueOrDefault(lexeme) >= OccupationCodeDeriver.MaxGroupSpread)
                    && HoldsAWholeHeadOf(fieldLexemes, name.NameLabel);
            })
            .Select(name => name.GroupConceptId)
            .ToHashSet(StringComparer.Ordinal);
        groupsOfNamesTheSpreadGateAloneDrops.ShouldNotBeEmpty(
            "the field must hold a whole head of a name it shares only scattered stems with, or the row proves nothing");

        var result = await deriver.DeriveAsync(field, ct);

        result.Candidates.Select(c => c.OccupationGroupConceptId)
            .Where(groupsOfNamesTheSpreadGateAloneDrops.Contains)
            .ShouldBeEmpty();
    }

    [Theory]
    [InlineData("Kock på Exempelkrogen")]
    public async Task AStemmedCandidate_CitesANameWhoseHeadTheFieldHolds(string field)
    {
        var ct = TestContext.Current.CancellationToken;
        var deriver = NewDeriver();
        var spread = await deriver.GetGroupSpreadAsync(ct);
        var fieldLexemes = LexemesOf(field);

        _oracle.Names
            .Where(name => LexemesOf(name.NameLabel).Any(lexeme =>
                fieldLexemes.Contains(lexeme) && spread.GetValueOrDefault(lexeme) < OccupationCodeDeriver.MaxGroupSpread))
            .GroupBy(name => name.GroupConceptId, StringComparer.Ordinal)
            .Where(group => group.Any(name => HoldsAWholeHeadOf(fieldLexemes, name.NameLabel))
                && !HoldsAWholeHeadOf(
                    fieldLexemes,
                    group.OrderByDescending(name => Overlap(fieldLexemes, name.NameLabel))
                        .ThenBy(name => name.NameLabel, StringComparer.Ordinal)
                        .First().NameLabel))
            .ShouldNotBeEmpty("a name the bound drops must outrank every name it keeps in one group, or the row proves nothing");

        var stemmed = (await deriver.DeriveAsync(field, ct)).Candidates
            .Where(c => c.MatchKind == OccupationMatchKind.StemmedTokenOverlap)
            .ToList();

        stemmed.ShouldAllBe(cited => HoldsAWholeHeadOf(fieldLexemes, cited.MatchedOn));
    }

    // #2369: "Teamledare" says no trade, and the taxonomy files it under the sales and marketing managers. The
    // rows are the exact pass, its other casing, and the stemmed pass alone and beside other titles.
    [Theory]
    [InlineData("Teamledare")]
    [InlineData("TEAMLEDARE")]
    [InlineData("Teamledare inom tillverkning")]
    [InlineData("Operatör, tidigare teamledare och projektledare")]
    public async Task ARoleNameWithoutATrade_ProposesNothing(string field)
    {
        var ct = TestContext.Current.CancellationToken;
        GroupOf("Teamledare").ShouldBe(GroupOf("Försäljningschef"));

        var result = await NewDeriver().DeriveAsync(field, ct);

        result.Candidates.ShouldBeEmpty();
    }

    // The trade beside the role name is still read, and the group is still reached by a name of its own.
    [Theory]
    [InlineData("Fordonsmontör, tidigare teamledare och projektledare", "Fordonsmontör")]
    [InlineData("Försäljningschef, tidigare teamledare", "Försäljningschef")]
    public async Task ATradeBesideARoleName_IsStillProposed(string field, string occupationName)
    {
        var ct = TestContext.Current.CancellationToken;

        var result = await NewDeriver().DeriveAsync(field, ct);

        var candidate = result.Candidates.ShouldHaveSingleItem();
        candidate.OccupationGroupConceptId.ShouldBe(GroupOf(occupationName));
        candidate.MatchedOn.ShouldBe(occupationName);
    }

    // An exact occupation name is found by the first pass, which the head bound does not read.
    [Theory]
    [InlineData("Devops utvecklare")]
    [InlineData("PR-konsult")]
    [InlineData("Projektledare, social inriktning")]
    public async Task AnExactOccupationName_IsStillAnExactMatch(string occupationName)
    {
        var ct = TestContext.Current.CancellationToken;
        var group = GroupOf(occupationName);

        var result = await NewDeriver().DeriveAsync(occupationName.ToUpperInvariant(), ct);

        result.Candidates
            .Single(c => c.OccupationGroupConceptId == group)
            .MatchKind.ShouldBe(OccupationMatchKind.ExactOccupationName);
    }

    // The union call reads each field against the bound on its own: a head split across two fields
    // admits nothing, and a field that holds a head keeps its group beside one that does not.
    [Fact]
    public async Task DeriveManyAsync_ReadsEachFieldAgainstTheBoundOnItsOwn()
    {
        var ct = TestContext.Current.CancellationToken;
        var kept = GroupOf("Systemutvecklare/Programmerare");
        var splitHead = GroupOf("Ledande montör, el");

        var result = await NewDeriver().DeriveManyAsync(["Ledande utvecklare", "Montör av elskåp", "Systemutvecklare"], ct);

        var groups = result.Candidates.Select(c => c.OccupationGroupConceptId).ToList();
        groups.ShouldContain(kept);
        groups.ShouldNotContain(splitHead);
    }

    [Fact]
    public async Task DeriveManyAsync_AMatchTheBoundDrops_DoesNotSetTheGroupsSourceOrder()
    {
        var ct = TestContext.Current.CancellationToken;
        const string droppedField = "Systemutveckling med inriktning mot webb";
        var first = _oracle.Names.Single(n => n.NameLabel == "Undersköterska, hemtjänst, äldreboende och habilitering");
        var later = _oracle.Names.Single(n => n.NameLabel == "Projektledare, social inriktning");
        var deriver = NewDeriver();

        var spread = await deriver.GetGroupSpreadAsync(ct);
        var fieldLexemes = LexemesOf(droppedField);
        LexemesOf(later.NameLabel)
            .Where(fieldLexemes.Contains)
            .ShouldContain(
                lexeme => spread.GetValueOrDefault(lexeme) < OccupationCodeDeriver.MaxGroupSpread,
                "the first field must share a stem with the later name that passes the spread gate, or the test proves nothing");
        string.CompareOrdinal(later.GroupLabel, first.GroupLabel).ShouldBeLessThan(
            0, "the later name's group must sort before the first name's by label, or the order below is the label's");

        var result = await deriver.DeriveManyAsync([droppedField, first.NameLabel, later.NameLabel], ct);

        result.Candidates.Single(c => c.OccupationGroupConceptId == first.GroupConceptId)
            .MatchKind.ShouldBe(OccupationMatchKind.ExactOccupationName);
        result.Candidates.Single(c => c.OccupationGroupConceptId == later.GroupConceptId)
            .MatchKind.ShouldBe(OccupationMatchKind.ExactOccupationName);
        var groups = result.Candidates.Select(c => c.OccupationGroupConceptId).ToList();
        groups.IndexOf(first.GroupConceptId).ShouldBeLessThan(groups.IndexOf(later.GroupConceptId));
    }
}
