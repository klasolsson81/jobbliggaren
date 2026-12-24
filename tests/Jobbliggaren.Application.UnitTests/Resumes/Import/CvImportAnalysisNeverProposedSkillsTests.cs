using System.Security;
using System.Text.Json;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Import;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;
using Jobbliggaren.Infrastructure.TextAnalysis;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Import;

// #2365, K3 (A): a skill concept that can reveal a special category is never proposed from a CV. The
// chain under test is the import's own: the real extractor over a synthetic DOCX, the real segmenter,
// the real resolver over the embedded taxonomy and the committed never-proposed artefact. Only the
// occupation deriver is substituted; it reads no skill. Every CV here is invented.
//
// CA2012: stubbing a ValueTask-returning port member is intercepted, never consumed.
#pragma warning disable CA2012
public class CvImportAnalysisNeverProposedSkillsTests
{
    private const string Politik = "43Qr_j5v_RHo";
    private const string FackligOrganisation = "AVfY_mxB_iyd";

    private const string Job = "Testledare — Kund Ett AB 2020 – 2023";
    private const string Degree = "Civilingenjör — Exempeluniversitetet 2012 – 2017";

    private static readonly Lazy<SkillResolver> Resolver =
        new(() => new SkillResolver(new SkillTaxonomyIndex(new LocalTextAnalyzer(new SnowballStemmer()))));

    private static readonly Lazy<NeverProposedSkillConcepts> NeverProposed = new(NeverProposedSkillConceptsLoader.Load);

    [Theory]
    [InlineData("politik")]
    [InlineData("Facklig organisation")]
    [InlineData("islam")]
    [InlineData("kristendom")]
    [InlineData("judendom")]
    [InlineData("hinduism")]
    [InlineData("autism")]
    [InlineData("teckenspråk")]
    [InlineData("romani")]
    [InlineData("jiddisch")]
    [InlineData("HBTQI-kompetens")]
    [InlineData("Sexuell hälsa")]
    public async Task AnArticle9Label_AsTheOnlySkillsItem_GivesNoProposal(string label)
    {
        var result = await AnalyzeAsync("Anna Andersson", "anna@example.com", "", "Kompetenser", label);

        result.Content.Skills.ShouldBe([label]);
        Unfiltered(result).ShouldNotBeEmpty();
        result.SkillProposals.ShouldBeEmpty();
    }

    // security-auditor's control D (2026-12-06): under the last degree, after a blank line, an inline
    // skills heading, and under it an interests line that the segmenter keeps as Skills items.
    [Fact]
    public async Task AnInterestsLineUnderAnInlineSkillsHeading_ProposesNoFilteredConcept()
    {
        var result = await AnalyzeAsync(
            "Anna Andersson",
            "anna@example.com",
            "Utbildning",
            "Systemutvecklare .NET, Exempelskolan, 2016-2018",
            "",
            "Kompetenser: C#, SQL",
            "Intressen: politik, schack");

        Unfiltered(result).ShouldContain(Politik);
        Proposed(result).ShouldNotContain(Politik);
        Proposed(result).ShouldBe(Unfiltered(result).Where(id => !NeverProposed.Value.Contains(id)));
        result.SkillProposals.Select(p => p.Label).ShouldContain("C#");
        result.SkillProposals.Select(p => p.Label).ShouldContain("SQL");
    }

    // security-auditor's forms A, B, E and F (2026-12-06, PR #2389), no blank line in any of them: a line
    // that is no skill, read as a Skills item under an inline heading inside an entry section (ADR 0195
    // D8), a lexicon v9 synonym, and a decorated heading (D9).
    public static TheoryData<string[], string[], string> LinesThatAreNoSkillUnderASkillsHeading => new()
    {
        {
            ["Erfarenhet", Job, "Utbildning", Degree, "Kompetenser: C#, SQL", "Intressen: politik, schack"],
            ["C#", "SQL", "Intressen: politik", "schack"],
            Politik
        },
        {
            ["Erfarenhet", Job, "Kompetenser: C#, SQL", "Förtroendevald — Facklig organisation Exempelfacket"],
            ["C#", "SQL", "Förtroendevald — Facklig organisation Exempelfacket"],
            FackligOrganisation
        },
        {
            [
                "Erfarenhet", Job, "Programmeringsspråk", "C#, Java",
                "Ombudsman — Facklig organisation Exempelfacket 2018 – 2021", "Utbildning", Degree,
            ],
            ["C#", "Java", "Ombudsman — Facklig organisation Exempelfacket 2018 – 2021"],
            FackligOrganisation
        },
        {
            ["Erfarenhet", Job, "● KOMPETENSER", "C#, SQL", "Ideellt engagemang i politik"],
            ["C#", "SQL", "Ideellt engagemang i politik"],
            Politik
        },
    };

    [Theory]
    [MemberData(nameof(LinesThatAreNoSkillUnderASkillsHeading))]
    public async Task ALineThatIsNoSkill_ReadAsASkillsItem_ProposesNoFilteredConcept(
        string[] lines, string[] skills, string filtered)
    {
        var result = await AnalyzeAsync(["Anna Andersson", "anna@example.com", .. lines]);

        result.Content.Skills.ShouldBe(skills);
        Unfiltered(result).ShouldContain(filtered);
        Proposed(result).ShouldNotBeEmpty();
        Proposed(result).ShouldBe(Unfiltered(result).Where(id => !NeverProposed.Value.Contains(id)));
    }

    // The lines ImportNeverProposedSkillsTests imports through the API.
    [Fact]
    public async Task FilteredConceptsUnderTheSkillsHeading_ResolveAndAreNotProposed()
    {
        var result = await AnalyzeAsync(
            "Anna Andersson", "anna.andersson@example.com", "Kompetenser", "C#, SQL, politik", "Facklig organisation");

        Unfiltered(result).ShouldContain(Politik);
        Unfiltered(result).ShouldContain(FackligOrganisation);
        Proposed(result).ShouldNotBeEmpty();
        Proposed(result).ShouldBe(Unfiltered(result).Where(id => !NeverProposed.Value.Contains(id)));
    }

    [Fact]
    public async Task ASkillBesideAFilteredOne_IsStillProposed()
    {
        var result = await AnalyzeAsync("Anna Andersson", "anna@example.com", "", "Kompetenser", "C#", "politik");

        result.Content.Skills.ShouldBe(["C#", "politik"]);
        Proposed(result).ShouldNotBeEmpty();
        Proposed(result).ShouldBe(Resolver.Value.ResolveDetailed(["C#"], CancellationToken.None).Select(r => r.ConceptId));
    }

    // Every surface the taxonomy gives a member: its preferred label and each synonym, one CV per surface.
    [Fact]
    public async Task AMembersLabelOrSynonym_AsASkillsItem_ProposesNoMember()
    {
        var surfaces = MemberSurfaces();
        surfaces.Count.ShouldBeGreaterThan(0);

        var proposedMembers = new List<string>();
        var resolvedToNoMember = new List<string>();
        foreach (var surface in surfaces)
        {
            var result = await AnalyzeAsync("Anna Andersson", "anna@example.com", "", "Kompetenser", surface);

            if (!Unfiltered(result).Any(NeverProposed.Value.Contains)
                && (!surface.Contains(',') || result.Content.Skills.SequenceEqual([surface])))
            {
                resolvedToNoMember.Add(surface);
            }

            proposedMembers.AddRange(Proposed(result).Where(NeverProposed.Value.Contains));
        }

        // Without this the loop could pass over text that never reached the resolver.
        resolvedToNoMember.ShouldBeEmpty();
        proposedMembers.ShouldBeEmpty();
    }

    private static List<string> Proposed(CvImportAnalysisResult result) =>
        [.. result.SkillProposals.Select(p => p.ConceptId)];

    // What the resolver alone gives for the Skills the chain segmented: the proposals before the filter.
    private static List<string> Unfiltered(CvImportAnalysisResult result) =>
        [.. Resolver.Value.ResolveDetailed(result.Content.Skills, CancellationToken.None).Select(r => r.ConceptId)];

    private static ValueTask<CvImportAnalysisResult> AnalyzeAsync(params string[] lines)
    {
        var deriver = Substitute.For<IOccupationCodeDeriver>();
        deriver.DeriveManyAsync(Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(new ValueTask<OccupationDerivationResult>(new OccupationDerivationResult(string.Empty, [])));

        var analysis = new CvImportAnalysis(
            new CvFileReader(NullLogger<CvFileReader>.Instance), CvParsingLexiconFixture.Segmenter(), deriver, Resolver.Value,
            NeverProposed.Value, CvParsingLexiconFixture.Port());

        return analysis.AnalyzeAsync(Docx(lines), CvFileKind.Docx, CancellationToken.None);
    }

    // One paragraph per line. An empty string is a paragraph that holds one space: the extractor keeps
    // it as a blank line, and drops a paragraph with no text at all.
    private static byte[] Docx(params string[] lines) =>
        DocxStoryFixture.Build(string.Concat(lines.Select(line =>
            "<w:p><w:r><w:t xml:space=\"preserve\">" + (line.Length == 0 ? " " : SecurityElement.Escape(line))
            + "</w:t></w:r></w:p>")));

    private static List<string> MemberSurfaces()
    {
        var assembly = typeof(Jobbliggaren.Infrastructure.AssemblyMarker).Assembly;
        using var taxonomy = JsonDocument.Parse(
            assembly.GetManifestResourceStream("Jobbliggaren.Infrastructure.Taxonomy.jobad-skill-taxonomy.v30.json")!);

        return
        [
            .. taxonomy.RootElement.GetProperty("skills").EnumerateArray()
                .Where(e => NeverProposed.Value.Contains(e.GetProperty("conceptId").GetString()!))
                .SelectMany(e => e.TryGetProperty("synonyms", out var synonyms) && synonyms.ValueKind == JsonValueKind.Array
                    ? synonyms.EnumerateArray().Select(s => s.GetString()!).Prepend(e.GetProperty("preferredLabel").GetString()!)
                    : [e.GetProperty("preferredLabel").GetString()!])
                .Select(surface => surface.Trim())
                .Distinct(StringComparer.Ordinal),
        ];
    }
}
