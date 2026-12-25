using System.Security;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// #2365, ADR 0210: the reserve for skill proposals, through the import's own chain: the real extractor over
// a synthetic DOCX, the real segmenter, the real resolver over the embedded taxonomy and the committed
// never-proposed artefact. Only the occupation deriver is substituted; it reads no skill. Every CV here is
// invented.
//
// CA2012: stubbing a ValueTask-returning port member is intercepted, never consumed.
#pragma warning disable CA2012
public class CvImportAnalysisSkillReserveTests
{
    private const string FackligOrganisation = "AVfY_mxB_iyd";

    private const string Job = "Lagerarbetare — Provlagret AB 2020 – 2023";

    private static readonly Lazy<SkillResolver> Resolver =
        new(() => new SkillResolver(new SkillTaxonomyIndex(new LocalTextAnalyzer(new SnowballStemmer()))));

    private static readonly Lazy<NeverProposedSkillConcepts> NeverProposed = new(NeverProposedSkillConceptsLoader.Load);

    [Fact]
    public async Task WithoutASkillsSection_TheSkillsInTheJobTextAreProposed()
    {
        var result = await AnalyzeAsync("Erfarenhet", Job, "Orderplockning och kundservice i ett centrallager.");

        result.Content.Skills.ShouldBeEmpty();
        Labels(result).ShouldBe(["Orderplockning", "kundservice"]);
        result.DeclaredSkillsProposed.ShouldBeFalse();
    }

    // A cook's own sentences. By stems alone the import would also propose Tårtor/Bakelser, baka and planera.
    [Fact]
    public async Task AnOrdinaryJobText_GivesTheSkillsItNames_AndNotWhatSharesAStemWithThem()
    {
        var result = await AnalyzeAsync(
            "Erfarenhet", "Kock — Provköket AB 2019 – 2024",
            "Planerade menyer efter säsong och beställde råvaror.",
            "Ansvarade för varmköket och för egenkontroll enligt HACCP.",
            "Tog hand om allergier och specialkost.",
            "Förberedde sallad och bakade bröd.",
            "Såg till att köket var rent.");

        Labels(result).ShouldBe(["HACCP", "Specialkost", "baka bröd"]);
    }

    // The same words under the headings the reserve reads, one CV per heading.
    [Theory]
    [InlineData("Projekt")]
    [InlineData("Uppdrag")]
    [InlineData("Kurser")]
    [InlineData("Certifikat")]
    [InlineData("Legitimation")]
    [InlineData("Körkort")]
    public async Task AnAllowedSection_GivesExactlyItsSkills(string heading) =>
        Labels(await AnalyzeAsync(heading, "TIG-svetsning", "Orderplockning, kundservice"))
            .ShouldBe(["Orderplockning", "TIG-svetsning", "kundservice"]);

    // One skill that is proposed from an allowed section, and one label that can reveal a special category,
    // exactly as the taxonomy writes it. Neither is proposed from a refused section, so what stops them is
    // the section and not the never-proposed list.
    [Theory]
    [InlineData("Intressen", "politik")]
    [InlineData("Förtroendeuppdrag", "Facklig organisation")]
    [InlineData("Profil", "autism")]
    [InlineData("Referenser", "islam")]
    [InlineData("Övrigt", "teckenspråk")]
    [InlineData("Utmärkelser", "politik")]
    [InlineData("Publikationer", "politik")]
    [InlineData("Språk", "romani")]
    [InlineData("Kontakt", "politik")]
    public async Task ARefusedSection_GivesNothing(string heading, string article9Label)
    {
        var result = await AnalyzeAsync(heading, article9Label, "Orderplockning", "kundservice");

        Resolver.Value.ResolveDetailed([article9Label], CancellationToken.None).ShouldNotBeEmpty();
        result.SkillProposals.ShouldBeEmpty();
    }

    [Fact]
    public async Task ThePreambleAnEmployerAndASchool_GiveNothing()
    {
        var result = await AnalyzeAsync(
            "Orderplockning och kundservice",
            "Erfarenhet", "Lagerarbetare — Kundservice AB 2020 – 2023",
            "Utbildning", "Gymnasieexamen — Orderplockning AB 2012 – 2015");

        result.Content.Experience.Single().Organization.ShouldBe("Kundservice AB");
        result.Content.Education.Single().Institution.ShouldBe("Orderplockning AB");
        result.SkillProposals.ShouldBeEmpty();
    }

    // K3 (A), in the last projection before ProposedSkill: a member only the reserve reaches.
    [Fact]
    public async Task ANeverProposedConceptOnlyTheReserveReaches_IsNotProposed()
    {
        const string line = "Orderplockning, Facklig organisation";
        var result = await AnalyzeAsync("Erfarenhet", Job, line);

        result.Content.Skills.ShouldBeEmpty();
        Resolver.Value.ResolveReserve([line], CancellationToken.None).Select(s => s.ConceptId)
            .ShouldContain(FackligOrganisation);
        Labels(result).ShouldBe(["Orderplockning"]);
    }

    // Every member, by its label, where only the reserve reads it.
    [Fact]
    public async Task NoMemberOfTheNeverProposedList_IsProposedFromAJobText()
    {
        var members = MemberLabels();
        members.Count.ShouldBeGreaterThan(500);

        var result = await AnalyzeAsync(["Erfarenhet", Job, .. members]);

        result.Content.Skills.ShouldBeEmpty();
        Resolver.Value
            .ResolveReserve(result.Content.Experience.Single().Description!.Split('\n'), CancellationToken.None)
            .Count(s => NeverProposed.Value.Contains(s.ConceptId)).ShouldBeGreaterThan(400);
        result.SkillProposals.ShouldNotContain(p => NeverProposed.Value.Contains(p.ConceptId));
    }

    [Fact]
    public async Task ADeclaredListThatResolvesSomething_IsNotDiluted()
    {
        var result = await AnalyzeAsync(
            "Erfarenhet", Job, "Orderplockning och kundservice i ett centrallager.", "", "Kompetenser", "SQL", "Exempelord");

        Labels(result).ShouldBe(["SQL", "SQL, frågespråk"]);
        result.DeclaredSkillsProposed.ShouldBeTrue();
    }

    // The reserve's proposals and none of the blocked ones, the one the job text names included.
    [Fact]
    public async Task ADeclaredListThatGivesOnlyNeverProposedConcepts_OpensTheReserve()
    {
        var result = await AnalyzeAsync(
            "Erfarenhet", Job, "Orderplockning, Facklig organisation", "", "Kompetenser", "politik");

        result.Content.Skills.ShouldBe(["politik"]);
        Labels(result).ShouldBe(["Orderplockning"]);
        result.DeclaredSkillsProposed.ShouldBeFalse();
    }

    [Fact]
    public async Task ADeclaredListWithOneSkillBesideANeverProposedOne_GivesThatSkillAlone()
    {
        var result = await AnalyzeAsync(
            "Erfarenhet", Job, "Orderplockning, Facklig organisation", "", "Kompetenser", "politik", "TIG-svetsning");

        result.Content.Skills.ShouldBe(["politik", "TIG-svetsning"]);
        Labels(result).ShouldBe(["TIG-svetsning"]);
        result.DeclaredSkillsProposed.ShouldBeTrue();
    }

    [Fact]
    public async Task WhereTheReserveAlsoReachesOnlyNeverProposedConcepts_NothingIsProposed()
    {
        const string line = "Facklig organisation";
        var result = await AnalyzeAsync("Erfarenhet", Job, line, "", "Kompetenser", "politik");

        Resolver.Value.ResolveReserve([line], CancellationToken.None).ShouldNotBeEmpty();
        result.SkillProposals.ShouldBeEmpty();
        result.DeclaredSkillsProposed.ShouldBeFalse();
    }

    [Fact]
    public async Task ADeclaredListThatResolvesNothing_OpensTheReserve()
    {
        var result = await AnalyzeAsync(
            "Erfarenhet", Job, "Orderplockning och kundservice i ett centrallager.", "", "Kompetenser", "Exempelord");

        result.Content.Skills.ShouldBe(["Exempelord"]);
        Labels(result).ShouldBe(["Orderplockning", "kundservice"]);
        result.DeclaredSkillsProposed.ShouldBeFalse();
    }

    // A sentence too long to be a skill is routed out of the Skills list, into a section whose heading is a
    // typed one. It has no free-section key, so the reserve does not read it (L3-2).
    [Fact]
    public async Task ASentenceRoutedOutOfTheSkillsList_IsNotRead()
    {
        var result = await AnalyzeAsync(
            "Kompetenser",
            "Jag har god vana av orderplockning i stora centrallager och av kundservice både på telefon och över disk i butik.");

        result.Content.Skills.ShouldBeEmpty();
        result.Content.Sections.Single().Heading.ShouldBe("Kompetenser");
        result.SkillProposals.ShouldBeEmpty();
    }

    private static List<string> Labels(CvImportAnalysisResult result) =>
        [.. result.SkillProposals.Select(p => p.Label).Order(StringComparer.Ordinal)];

    private static List<string> MemberLabels()
    {
        using var artefact = System.Text.Json.JsonDocument.Parse(
            typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly.GetManifestResourceStream(
                "Jobbliggaren.Infrastructure.Taxonomy.never-proposed-skill-concepts.v30.json")!);

        return [.. artefact.RootElement.GetProperty("concepts").EnumerateArray()
            .Select(c => c.GetProperty("preferredLabel").GetString()!)];
    }

    private static ValueTask<CvImportAnalysisResult> AnalyzeAsync(params string[] lines)
    {
        var deriver = Substitute.For<IOccupationCodeDeriver>();
        deriver.DeriveManyAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<OccupationDerivationResult>(new OccupationDerivationResult(string.Empty, [])));

        var analysis = new CvImportAnalysis(
            new CvFileReader(NullLogger<CvFileReader>.Instance), CvParsingLexiconFixture.Segmenter(), deriver, Resolver.Value,
            NeverProposed.Value, CvParsingLexiconFixture.Port());

        return analysis.AnalyzeAsync(
            Docx(["Anna Andersson", "anna@example.com", .. lines]), CvFileKind.Docx, CancellationToken.None);
    }

    // One paragraph per line; an empty string is a blank line.
    private static byte[] Docx(IEnumerable<string> lines) =>
        DocxStoryFixture.Build(string.Concat(lines.Select(line =>
            "<w:p><w:r><w:t xml:space=\"preserve\">" + (line.Length == 0 ? " " : SecurityElement.Escape(line))
            + "</w:t></w:r></w:p>")));
}
