using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.QA.Corpus.Generation;
using Jobbliggaren.QA.Corpus.Harness;
using Jobbliggaren.QA.Corpus.Layout;
using Shouldly;

namespace Jobbliggaren.QA.Corpus;

/// <summary>
/// The §2b oracle, pinned per fate (#2357). The subject is the corpus's OWN derivation over a model
/// and a promoted CV built through the real Domain (<c>Resume.CreateFromParsed</c>), so nothing about
/// the product is asserted here: the question is whether the tracer tells each placement apart.
///
/// <para>The definition is frozen in the commit that first publishes §2b, before any router exists in
/// the tree (senior-cto-advisor, d3-next §5.1): an axis tuned after the behaviour it reports could not
/// be told from one written to report whatever that behaviour produced.</para>
/// </summary>
public sealed class BlockFateTracerTests
{
    private const string Employer = "Exempelbolaget AB";
    private const string EmployerRole = "Testledare";
    private const string EmployerPeriod = "2020 - 2023";
    private const string EmployerBullet = "Ledde testarbetet för betalflödet.";

    private const string Institution = "Exempelhögskolan";
    private const string Degree = "Kandidatexamen i systemvetenskap";
    private const string EducationPeriod = "2015 - 2018";

    private const string FreelanceRole = "Frilansande fotograf";
    private const string FreelancePeriod = "2018 - 2019";
    private const string FreelanceBullet = "Fotograferade bröllop åt privatpersoner.";

    private static readonly CvModel Model = CvModel.Swedish with
    {
        Employments = [new EmploymentBlock(Employer, EmployerRole, EmployerPeriod, EmployerBullet)],
        Educations = [new EducationBlock(Institution, Degree, EducationPeriod)],
        UnattributedExperience = [new UnattributedBlock(FreelanceRole, FreelancePeriod, FreelanceBullet)],
    };

    // Every authored text, as an extracted text that carries all of them.
    private static readonly string RawText = string.Join('\n',
        EmployerRole, Employer, EmployerPeriod, EmployerBullet,
        FreelanceRole, FreelancePeriod, FreelanceBullet,
        Degree, Institution, EducationPeriod);

    private static readonly Experience OwnEmployment = new(Employer, EmployerRole, null, null, EmployerBullet, EmployerPeriod);
    private static readonly Education OwnEducation = new(Institution, Degree, null, null, EducationPeriod);

    [Fact]
    public void AuthoredEntryBlocks_AreDerivedFromTheFourEntryLists_EachTracedByItsKey()
    {
        var blocks = Model.AuthoredEntryBlocks;

        blocks.Select(b => (b.Kind, b.Key)).ShouldBe(
        [
            (AuthoredBlockKind.Employment, Employer),
            (AuthoredBlockKind.UnattributedExperience, FreelanceRole),
            (AuthoredBlockKind.Education, Institution),
        ]);
        blocks.Single(b => b.Kind == AuthoredBlockKind.UnattributedExperience).Texts
            .ShouldBe([FreelanceRole, FreelancePeriod, FreelanceBullet]);
    }

    [Fact]
    public void Fate_WhenTheMarkerIsTheCompanyField_IsOwnField()
    {
        var fate = FateOf(Employer, Promote(experiences: [OwnEmployment], educations: [OwnEducation]));

        fate.Fate.ShouldBe(BlockFate.OwnField);
    }

    [Fact]
    public void Fate_WhenTheMarkerIsTheInstitutionField_IsOwnField()
    {
        var fate = FateOf(Institution, Promote(experiences: [OwnEmployment], educations: [OwnEducation]));

        fate.Fate.ShouldBe(BlockFate.OwnField);
    }

    [Fact]
    public void Fate_WhenTheRoleKeyIsARoleField_IsOwnField()
    {
        // The pre-β-3 inflation shape: a block with no employer promoted as an employment with a
        // fabricated company. Its role IS a role field, which is all OwnField claims for this kind.
        var fate = FateOf(FreelanceRole, Promote(
            experiences: [OwnEmployment, new Experience(FreelancePeriod, FreelanceRole, null, null, null, FreelancePeriod)]));

        fate.Fate.ShouldBe(BlockFate.OwnField);
    }

    [Fact]
    public void Fate_WhenTheMarkerIsFusedIntoTheCompanyValue_IsInItsSectionNotAsItsField()
    {
        // Exact equality, the marker trace's structural contract: a company that CONTAINS the
        // employer is not it. Widening the test to Contains turns this row into OwnField.
        var fate = FateOf(Employer, Promote(
            experiences: [new Experience(Employer + ", Göteborg", EmployerRole, null, null, null, EmployerPeriod)]));

        fate.Fate.ShouldBe(BlockFate.InItsSectionNotAsItsField);
        fate.Section.ShouldBe(nameof(LinearSectionKind.Experience));
    }

    [Fact]
    public void Fate_WhenTheSlotsAreSwapped_IsInItsSectionNotAsItsField()
    {
        var fate = FateOf(Employer, Promote(
            experiences: [new Experience(EmployerRole, Employer, null, null, null, EmployerPeriod)]));

        fate.Fate.ShouldBe(BlockFate.InItsSectionNotAsItsField);
    }

    [Fact]
    public void Fate_RoleKeyedBlockInAFreeSectionUnderTheDocumentsHeadingWithEveryText_IsDemotedVerbatim()
    {
        var fate = FateOf(FreelanceRole, Promote(
            experiences: [OwnEmployment],
            sections: [Section(Model.Headings.Experience, Entry(FreelanceRole, FreelancePeriod, FreelanceBullet))]));

        fate.Fate.ShouldBe(BlockFate.DemotedToFreeSection);
        fate.Section.ShouldBe(Model.Headings.Experience);
        fate.UnderDocumentHeading.ShouldBe(true);
        fate.EveryCarriedTextInOneEntry.ShouldBe(true);
    }

    [Fact]
    public void Fate_EducationInAFreeSectionUnderTheDocumentsEducationHeading_IsUnderTheDocumentsHeading()
    {
        // The side decides which document heading is the block's own: an education is held under
        // the EDUCATION heading, never the experience one.
        var fate = FateOf(Institution, Promote(
            experiences: [OwnEmployment],
            sections: [Section(Model.Headings.Education, Entry(Institution, EducationPeriod))]));

        fate.Fate.ShouldBe(BlockFate.DemotedToFreeSection);
        fate.UnderDocumentHeading.ShouldBe(true);
    }

    [Fact]
    public void Fate_FreeSectionUnderAHeadingTheDocumentDidNotWrite_SaysNotUnderTheDocumentsHeading()
    {
        // The minted-heading mutation: "Övrigt" is a heading no model writes.
        var fate = FateOf(FreelanceRole, Promote(
            experiences: [OwnEmployment],
            sections: [Section("Övrigt", Entry(FreelanceRole, FreelancePeriod, FreelanceBullet))]));

        fate.Fate.ShouldBe(BlockFate.DemotedToFreeSection);
        fate.Section.ShouldBe("Övrigt");
        fate.UnderDocumentHeading.ShouldBe(false);
    }

    [Fact]
    public void Fate_HeadingInAnotherCasing_SaysNotUnderTheDocumentsHeading()
    {
        // Ordinal, casing included: the heading the user wrote is the one the document carries.
        var fate = FateOf(FreelanceRole, Promote(
            experiences: [OwnEmployment],
            sections: [Section(Model.Headings.Experience.ToLowerInvariant(), Entry(FreelanceRole, FreelancePeriod, FreelanceBullet))]));

        fate.UnderDocumentHeading.ShouldBe(false);
    }

    [Fact]
    public void Fate_ACarriedTextMissingFromTheEntry_SaysNotEveryCarriedText()
    {
        var fate = FateOf(FreelanceRole, Promote(
            experiences: [OwnEmployment],
            sections: [Section(Model.Headings.Experience, Entry(FreelanceRole, FreelancePeriod))]));

        fate.Fate.ShouldBe(BlockFate.DemotedToFreeSection);
        fate.EveryCarriedTextInOneEntry.ShouldBe(false);
    }

    [Fact]
    public void Fate_ABlockSplitAcrossTwoEntries_SaysNotEveryCarriedText()
    {
        var fate = FateOf(FreelanceRole, Promote(
            experiences: [OwnEmployment],
            sections: [Section(Model.Headings.Experience, Entry(FreelanceRole, FreelancePeriod), Entry(FreelanceBullet))]));

        fate.EveryCarriedTextInOneEntry.ShouldBe(false);
    }

    [Fact]
    public void Fate_ATextTheExtractedTextDoesNotCarry_IsNotRequiredInTheEntry()
    {
        // The role-less arm's shape: the renderer never writes the employment's role, so the
        // extracted text does not carry it and the entry is not asked to.
        var rawWithoutTheRole = RawText.Replace(EmployerRole + "\n", string.Empty, StringComparison.Ordinal);
        var promoted = Promote(
            experiences: [new Experience("Annat AB", "Utvecklare", null, null, null, null)],
            sections: [Section(Model.Headings.Experience, Entry(Employer + ", Göteborg", EmployerPeriod, EmployerBullet))]);

        var fate = BlockFateTracer.Trace(Model, rawWithoutTheRole, promoted).Single(f => f.Block.Key == Employer);

        fate.Fate.ShouldBe(BlockFate.DemotedToFreeSection);
        fate.EveryCarriedTextInOneEntry.ShouldBe(true);
    }

    [Fact]
    public void Fate_WhenTheKeyIsInTheSummary_IsInAnotherSection_NamingIt()
    {
        var fate = FateOf(FreelanceRole, Promote(
            experiences: [OwnEmployment], summary: $"Har arbetat som {FreelanceRole} i ett år."));

        fate.Fate.ShouldBe(BlockFate.InAnotherSection);
        fate.Section.ShouldBe(nameof(LinearSectionKind.Summary));
    }

    [Fact]
    public void Fate_WhenTheKeyIsOnlyInThePreamble_IsInPreamble()
    {
        var fate = FateOf(FreelanceRole, Promote(experiences: [OwnEmployment], preamble: FreelanceRole));

        fate.Fate.ShouldBe(BlockFate.InPreamble);
    }

    [Fact]
    public void Fate_WhenTheKeyIsNowhereInThePromotedCv_IsNotInPromotedCv()
    {
        var fate = FateOf(FreelanceRole, Promote(experiences: [OwnEmployment]));

        fate.Fate.ShouldBe(BlockFate.NotInPromotedCv);
    }

    [Theory]
    [InlineData(Institution, BlockFate.OwnField)]
    [InlineData("Exempelgymnasiet", BlockFate.InItsSectionNotAsItsField)]
    public void Fate_OfAnEducationsDetailLine_IsItsOwnFieldOnlyOnTheEducationItWasWrittenUnder(
        string describedInstitution, BlockFate expected)
    {
        const string Detail = "Examensarbete om testautomation.";
        var model = Model with { Educations = [new EducationBlock(Institution, Degree, EducationPeriod, Detail)] };
        var promoted = Promote(
            experiences: [OwnEmployment],
            educations: [OwnEducation with { Institution = describedInstitution, Description = Detail }]);

        BlockFateTracer.Trace(model, RawText + "\n" + Detail, promoted)
            .Single(f => f.Block.Key == Detail).Fate.ShouldBe(expected);
    }

    [Fact]
    public void Fate_OfAProfileLink_IsItsOwnFieldOnlyWhenTheContactHoldsItWordForWord()
    {
        const string Link = "LinkedIn: testa-testsson";
        var model = Model with { Links = [Link] };

        BlockFate Fate(Resume promoted) => BlockFateTracer.Trace(model, RawText + "\n" + Link, promoted)
            .Single(f => f.Block.Key == Link).Fate;

        Fate(Promote(links: [Link])).ShouldBe(BlockFate.OwnField);
        Fate(Promote(links: ["testa-testsson"])).ShouldBe(BlockFate.NotInPromotedCv);
        Fate(Promote(preamble: Link)).ShouldBe(BlockFate.InPreamble);
    }

    [Fact]
    public void Fate_OnARowThatDidNotPromote_IsNotAssessed()
    {
        BlockFateTracer.Trace(Model, RawText, promoted: null)
            .ShouldAllBe(f => f.Fate == BlockFate.NotAssessed);
    }

    [Fact]
    public void Fate_WhenTheKeyIsNotInTheExtractedText_IsNotInExtractedText_EvenOnARowThatDidNotPromote()
    {
        var rawWithoutTheRole = RawText.Replace(FreelanceRole, string.Empty, StringComparison.Ordinal);

        BlockFateTracer.Trace(Model, rawWithoutTheRole, promoted: null)
            .Single(f => f.Block.Key == FreelanceRole).Fate.ShouldBe(BlockFate.NotInExtractedText);
    }

    private static BlockFateTrace FateOf(string key, Resume promoted) =>
        BlockFateTracer.Trace(Model, RawText, promoted).Single(f => f.Block.Key == key);

    private static ResumeSection Section(string heading, params SectionEntry[] entries) => new(heading, entries);

    private static SectionEntry Entry(params string[] lines) => new(null, lines);

    private static Resume Promote(
        IReadOnlyList<Experience>? experiences = null,
        IReadOnlyList<Education>? educations = null,
        IReadOnlyList<ResumeSection>? sections = null,
        string? summary = null,
        string? preamble = null,
        IReadOnlyList<string>? links = null)
    {
        var content = new ResumeContent(
            new PersonalInfo("Anna Andersson", null, null, null, links),
            experiences: experiences,
            educations: educations,
            summary: summary,
            sections: sections,
            preamble: preamble);

        var created = Resume.CreateFromParsed(
            JobSeekerId.New(), "CV", content, ParsedResumeId.New(), ResumeLanguage.Sv, FixedClock.Default);
        created.IsSuccess.ShouldBeTrue(created.IsFailure ? created.Error.Code : string.Empty);
        return created.Value;
    }
}

/// <summary>The §2b role keys carry the marker oracle's duty (#2357), so the model validator holds them
/// to the same rules: distinct, and inside no other authored text.</summary>
public sealed class CvGroundTruthRoleKeyTests
{
    [Fact]
    public void Validate_EveryCatalogModel_HasNoRoleKeyProblem()
    {
        LayoutCaseCatalog.All
            .SelectMany(c => CvGroundTruth.Validate(c.Model))
            .Where(p => p.Contains("role key", StringComparison.Ordinal))
            .ShouldBeEmpty();
    }

    [Fact]
    public void Validate_TwoIdenticalRoleKeys_IsAProblem()
    {
        var model = CvModel.Swedish with
        {
            UnattributedExperience = [new UnattributedBlock("Frilansande fotograf", "2018 - 2019", "Bröllop.")],
            UndatedRoleOnlyExperience = [new UndatedRoleOnlyBlock("Frilansande fotograf", "Evenemang.")],
        };

        CvGroundTruth.Validate(model).ShouldContain(p => p.Contains("two role keys are identical", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ARoleKeyInsideAnotherBlocksText_IsAProblem()
    {
        var model = CvModel.Swedish with
        {
            UnattributedExperience = [new UnattributedBlock("Fotograf", "2018 - 2019", "Arbetade som Fotograf åt byråer.")],
        };

        CvGroundTruth.Validate(model).ShouldContain(p => p.Contains("role key 'Fotograf' also occurs", StringComparison.Ordinal));
    }

    [Fact]
    public void Validate_ARoleKeyEqualToAnEmploymentsRole_IsAProblem()
    {
        // Equal to an employment's role, the key would read as its own field off that employment.
        var model = CvModel.Swedish with
        {
            UnattributedExperience = [new UnattributedBlock(CvModel.Swedish.Employments[0].Role, "2026 - 2026", "Uppdrag.")],
        };

        CvGroundTruth.Validate(model).ShouldContain(p => p.Contains("role key", StringComparison.Ordinal));
    }
}
