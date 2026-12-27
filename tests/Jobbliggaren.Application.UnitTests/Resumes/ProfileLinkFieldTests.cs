using System.Text.Json;
using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Resumes;
using Jobbliggaren.Application.Resumes.Abstractions;
using Jobbliggaren.Application.Resumes.Commands.PromoteParsedResume;
using Jobbliggaren.Application.Resumes.Commands.UpdateMasterContent;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Queries;
using Jobbliggaren.Application.Resumes.Queries.GetParsedResume;
using Jobbliggaren.Application.Resumes.Rendering.Abstractions;
using Jobbliggaren.Application.Resumes.Review.Abstractions;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Application.UnitTests.Resumes.Parsing;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Persistence;
using Jobbliggaren.Infrastructure.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Resumes.Rendering;
using Jobbliggaren.Infrastructure.Security;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes;

/// <summary>
/// #2356 (ADR 0215): a profile link travels from the parse to the saved CV and out again, word for
/// word, and is not shown from an import that holds a personnummer. All CVs here are invented.
/// </summary>
[Collection("QuestPdfRendering")]
public class ProfileLinkFieldTests
{
    private const string Labelled = "LinkedIn: testa-testsson";
    private const string Address = "github.com/testa-testsson";
    private const string Pnr = "811218-9876";

    private static readonly JsonSerializerOptions Json = EncryptedFieldRegistry.ContentJsonOptions;

    private readonly Guid _userId = Guid.NewGuid();

    // ── Storage: optional and last, so an older row reads as no links ───────────────────────────────

    [Theory]
    [InlineData("""{"fullName":null,"email":"testa@example.com","phone":null,"location":null}""")]
    [InlineData("""{"fullName":null,"email":"testa@example.com","phone":null,"location":null,"links":null}""")]
    [InlineData("""{"fullName":null,"email":"testa@example.com","phone":null,"location":null,"links":[],"x":1}""")]
    public void StoredContact_WithoutLinks_ReadsAsNoLinks(string contact)
    {
        var saved = JsonSerializer.Deserialize<ResumeContent>($$"""{"personalInfo":{{contact}}}""", Json)!;
        var parsed = JsonSerializer.Deserialize<ParsedResumeContent>($$"""{"contact":{{contact}}}""", Json)!;

        saved.PersonalInfo.ShouldBe(new PersonalInfo(null, "testa@example.com", null, null));
        parsed.Contact.ShouldBe(new ParsedContact(null, "testa@example.com", null, null));
    }

    [Fact]
    public void StoredLinks_ComeBackWordForWordAndInOrder()
    {
        var saved = JsonSerializer.Deserialize<ResumeContent>(JsonSerializer.Serialize(SavedCv(), Json), Json)!;
        var parsed = JsonSerializer.Deserialize<ParsedResumeContent>(JsonSerializer.Serialize(ParsedCv(), Json), Json)!;

        saved.PersonalInfo.Links.ShouldBe([Labelled, Address]);
        parsed.Contact.Links.ShouldBe([Labelled, Address]);
    }

    // ── The save and the transport ──────────────────────────────────────────────────────────────────

    [Fact]
    public void TheAutomaticSave_AndTheMappers_CarryTheLinks()
    {
        var projected = AutoPromoteContentMapper.ToContentDto(ParsedCv());
        projected.PersonalInfo.Links.ShouldBe([Labelled, Address]);

        var domain = ResumeContentMapper.ToDomain(projected);
        domain.PersonalInfo.Links.ShouldBe([Labelled, Address]);
        domain.ToDto().PersonalInfo.Links.ShouldBe([Labelled, Address]);
    }

    // The same links as the import's reader refuses: both ask ProfileLinkScan.
    [Theory]
    [MemberData(nameof(ProfileLinkScanCases.WithAPersonnummer), MemberType = typeof(ProfileLinkScanCases))]
    public void TheGuard_RefusesALinkWithAPersonnummer_AsTheReaderDoes(string link)
    {
        var content = Submitted([Address, link]);

        ResumeContentPersonnummerGuard.Check(content).Error.Code.ShouldBe("Resume.PersonnummerMustBeRemoved");
        ResumeContentPersonnummerGuard.Check(Submitted([Address])).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task AnEdit_ThatDoesNotStateTheLinks_KeepsThem_AndAnEmptyListRemovesThem()
    {
        var db = TestAppDbContextFactory.Create();
        var resume = await SeedSavedAsync(db);
        var sut = new UpdateMasterContentCommandHandler(
            db, CurrentUser(), FakeDateTimeProvider.Default, Substitute.For<IFailedAccessLogger>(),
            Substitute.For<IResumeReviewReconciler>());

        (await sut.Handle(new(resume.Id.Value, Submitted(null)), CancellationToken.None)).IsSuccess.ShouldBeTrue();
        resume.MasterVersion.Content.PersonalInfo.Links.ShouldBe([Labelled, Address]);

        (await sut.Handle(new(resume.Id.Value, Submitted([])), CancellationToken.None)).IsSuccess.ShouldBeTrue();
        resume.MasterVersion.Content.PersonalInfo.Links.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task APromote_ThatDoesNotStateTheLinks_TakesTheParses_AndAnEmptyListRemovesThem(bool isStated)
    {
        var db = TestAppDbContextFactory.Create();
        var parsed = await SeedParsedAsync(db);
        var sut = new PromoteParsedResumeCommandHandler(
            db, CurrentUser(), FakeDateTimeProvider.Default, Substitute.For<IFailedAccessLogger>(),
            Substitute.For<IResumeReviewReconciler>());

        var result = await sut.Handle(new(parsed.Id.Value, "CV", Submitted(isStated ? [] : null)), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        db.Resumes.Local.ShouldHaveSingleItem().MasterVersion.Content.PersonalInfo.Links
            .ShouldBe(isStated ? [] : [Labelled, Address]);
    }

    // The personnummer guard reads every link in the handler, so the number and the length are settled before it.
    [Theory]
    [InlineData(5, 200, true)]
    [InlineData(6, 10, false)]
    [InlineData(20_000, 199, false)]
    [InlineData(1, 201, false)]
    [InlineData(0, 0, true)]
    public void AWrite_WithTooManyOrTooLongLinks_IsRefusedBeforeTheHandler(int count, int length, bool isValid)
    {
        var content = Submitted([.. Enumerable.Repeat(new string('a', length), count)]);

        new PromoteParsedResumeCommandValidator().Validate(new PromoteParsedResumeCommand(Guid.NewGuid(), "CV", content))
            .IsValid.ShouldBe(isValid);
        new UpdateMasterContentCommandValidator().Validate(new UpdateMasterContentCommand(Guid.NewGuid(), content))
            .IsValid.ShouldBe(isValid);
    }

    // ── What is shown of an import ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnImport_ShowsItsLinks_OnlyWhenNoPersonnummerWasFound(bool flagged)
    {
        var outcome = flagged
            ? PersonnummerScanOutcome.FromMatches(PersonnummerScanner.Scan(Pnr), false)
            : PersonnummerScanOutcome.None;
        var parsed = Parsed(new JobSeekerId(Guid.NewGuid()), outcome);

        parsed.ToDetailDto(blockReason: null, hasOriginal: false).Content.Contact.Links
            .ShouldBe(flagged ? [] : [Labelled, Address]);

        var pdf = await new CvRenderer().RenderAsync(
            parsed, CvTemplateOptions.Default, RenderProfile.Ats, TestContext.Current.CancellationToken);
        var text = TextOf(pdf);
        text.Contains(Address, StringComparison.Ordinal).ShouldBe(!flagged);
        text.ShouldContain("testa@example.com"); // the document itself was rendered
    }

    // ── What the saved CV shows ─────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(nameof(CvTemplate.Klar), RenderProfile.Ats)]
    [InlineData(nameof(CvTemplate.Klar), RenderProfile.Visual)]
    [InlineData(nameof(CvTemplate.Accentlinje), RenderProfile.Visual)]
    [InlineData(nameof(CvTemplate.MorkPanel), RenderProfile.Visual)]
    public async Task TheDocument_PrintsEachLinkOnce_AlsoALinkAsLongAsTheLimit(string template, RenderProfile profile)
    {
        var longest = "https://example.com/" + new string('a', PersonalInfo.MaxLinkLength - 20);
        var content = SavedCv() with
        {
            PersonalInfo = new PersonalInfo(null, "testa@example.com", null, null, [Address, longest]),
        };
        var options = CvTemplateOptions.Default with { Template = CvTemplate.FromName(template) };

        var pdf = await new CvRenderer().RenderAsync(
            content, ResumeLanguage.Sv, options, profile, TestContext.Current.CancellationToken);

        // The narrow panel breaks a long address over lines, so the text is compared without them.
        var text = string.Concat(TextOf(pdf).Where(c => !char.IsWhiteSpace(c)));
        text.Split(Address).Length.ShouldBe(2);
        text.Split(longest).Length.ShouldBe(2);
    }

    // ── The review does not judge links ─────────────────────────────────────────────────────────────

    [Fact]
    public void ALinkAlone_IsNoContactSection_ForTheReview()
    {
        DetectedSections(new PersonalInfo(null, null, null, null, [Labelled]))
            .ShouldNotContain(ParsedSectionKind.Contact);
        DetectedSections(new PersonalInfo(null, null, "070-174 06 05", null, [Labelled]))
            .ShouldContain(ParsedSectionKind.Contact);
    }

    private static IReadOnlyList<ParsedSectionKind> DetectedSections(PersonalInfo person)
    {
        var content = new ResumeContent(person, summary: "Testare med vana av webb.");
        return CvReviewContext
            .FromCanonical(content, ResumeContentLinearizer.Linearize(content), ResumeLanguage.Sv)
            .DetectedSections;
    }

    // ── Fixtures ────────────────────────────────────────────────────────────────────────────────────

    private static ResumeContent SavedCv() =>
        new(new PersonalInfo("Testa Testsson", "testa@example.com", null, "Åkersberga", [Labelled, Address]));

    private static ParsedResumeContent ParsedCv() =>
        new(new ParsedContact("Testa Testsson", "testa@example.com", null, "Åkersberga", [Labelled, Address]));

    private static ResumeContentDto Submitted(IReadOnlyList<string>? links) =>
        new(new PersonalInfoDto("Testa Testsson", "testa@example.com", null, null, links), [], [], [], null);

    private static ParsedResume Parsed(JobSeekerId owner, PersonnummerScanOutcome outcome) =>
        ParsedResume.Create(
            owner, "testa-cv.pdf", "application/pdf", ResumeLanguage.Sv, ParsedCv(),
            $"Testa Testsson | testa@example.com | {Labelled} | {Address} | Åkersberga",
            ParseConfidence.FromSections(
                [new SectionConfidence(ParsedSectionKind.Contact, SectionConfidenceLevel.Confident, [])]),
            outcome, [], FakeDateTimeProvider.Default).Value;

    private ICurrentUser CurrentUser()
    {
        var user = Substitute.For<ICurrentUser>();
        user.UserId.Returns(_userId);
        return user;
    }

    private async Task<JobSeekerId> SeedOwnerAsync(AppDbContext db)
    {
        var clock = FakeDateTimeProvider.Default;
        var seeker = JobSeeker.Register(_userId, TermsAcceptance.AcceptCurrent(clock), clock).Value;
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(CancellationToken.None);
        return seeker.Id;
    }

    private async Task<ParsedResume> SeedParsedAsync(AppDbContext db)
    {
        var parsed = Parsed(await SeedOwnerAsync(db), PersonnummerScanOutcome.None);
        db.ParsedResumes.Add(parsed);
        await db.SaveChangesAsync(CancellationToken.None);
        return parsed;
    }

    private async Task<Resume> SeedSavedAsync(AppDbContext db)
    {
        var resume = Resume.CreateFromParsed(
            await SeedOwnerAsync(db), "CV", SavedCv(), ParsedResumeId.New(), ResumeLanguage.Sv,
            FakeDateTimeProvider.Default).Value;
        db.Resumes.Add(resume);
        await db.SaveChangesAsync(CancellationToken.None);
        return resume;
    }

    private static string TextOf(RenderedCv pdf) =>
        PdfPigOpenXmlCvTextExtractor
            .Extract(pdf.PdfBytes, CvFileKind.Pdf, TestContext.Current.CancellationToken).RawText;
}
