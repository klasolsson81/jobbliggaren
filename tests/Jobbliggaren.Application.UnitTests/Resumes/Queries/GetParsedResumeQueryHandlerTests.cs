using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Common.Auditing;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Application.Resumes.Queries.GetParsedResume;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Files;
using Jobbliggaren.Domain.Resumes.Parsing;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Queries;

/// <summary>
/// Fas 4 STEG B / B1b — the read handler returning the OWNING job seeker's PendingReview
/// parsed-CV staging artifact: the fail-closed IDOR orchestration (resolve owner → owner-scoped
/// FirstOrDefault → cross-user/not-found → null + audit) and, since #1060 PR C, the derived
/// auto-promote block reason.
///
/// <para><b>Correction (#1060 PR C, found by <c>test-writer</c>).</b> This docblock used to say
/// the happy path could NOT be unit-tested here, because InMemory + <c>AsNoTracking</c>
/// re-materializes the artifact with a null <c>Content</c> (the EF-Ignore'd encrypted Form-B
/// shadow only the real decryption interceptor populates). The premise is true; the conclusion
/// was false. <see cref="FakeContentHydrationInterceptor"/> is the house seam for exactly this,
/// it sets <c>Content</c> on MATERIALIZATION (so tracking is irrelevant), and
/// <c>GetResumeAtsTextQueryHandlerTests</c> / <c>GetResumeByIdQueryHandlerTests</c> both use it
/// against the same load shape — the latter noting in as many words that "the seam, not the
/// intent, was missing". The seam's own docblock even names THIS file as where it is
/// documented, while this file denied it existed. The real decrypt path stays proven end to end
/// by <c>GetParsedResumeEndpointTests</c>; what belongs here is the derivation's own branches,
/// which integration tests cover only where a production import can reach them.</para>
/// </summary>
public class GetParsedResumeQueryHandlerTests
{
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly IFailedAccessLogger _failedAccess = Substitute.For<IFailedAccessLogger>();
    private readonly Guid _userId = Guid.NewGuid();

    public GetParsedResumeQueryHandlerTests()
    {
        _currentUser.UserId.Returns(_userId);
    }

    private GetParsedResumeQueryHandler CreateSut(Infrastructure.Persistence.AppDbContext db) =>
        new(db, _currentUser, _failedAccess, FakeDateTimeProvider.Default);

    /// <summary>A context whose materialization hydrates the EF-Ignore'd Form-B shadow, the way
    /// the real decryption interceptor does. Without it the read path answers only the two
    /// plaintext gates; with it the Tier-2 derivation is reachable in a unit test.</summary>
    private static Infrastructure.Persistence.AppDbContext CreateHydratedDb(
        ParsedResumeContent content) =>
        TestAppDbContextFactory.Create(
            new FakeContentHydrationInterceptor(parsedContent: content));

    private static ParsedResume BuildParsedResume(JobSeekerId owner)
    {
        var content = new ParsedResumeContent(
            new ParsedContact("Anna Andersson", "anna@example.com", "070-1234567", "Stockholm"),
            profile: "Erfaren backend-utvecklare.",
            experience: [new ParsedExperience("Backend-utvecklare", "Acme AB", "2021–2024", "Acme AB, 2021–2024")],
            education: [new ParsedEducation("KTH", "Civilingenjör", "2015–2020", "KTH 2015–2020")],
            skills: ["C#", "PostgreSQL"],
            languages: ["Svenska", "Engelska"]);

        var confidence = ParseConfidence.FromSections(
        [
            new SectionConfidence(ParsedSectionKind.Contact, SectionConfidenceLevel.Confident, []),
            new SectionConfidence(ParsedSectionKind.Experience, SectionConfidenceLevel.Confident, []),
        ]);

        return ParsedResume.Create(
            owner, "CV_Anna.pdf", "application/pdf", ResumeLanguage.Sv,
            content, "Anna Andersson\nLedde teamet.", confidence,
            PersonnummerScanOutcome.None,
            [new ProposedOccupation("q8wL_kdi_WaW", "Systemutvecklare", "Backend-utvecklare")],
            FakeDateTimeProvider.Default).Value;
    }

    private static async Task<ParsedResume> SeedOwnedAsync(
        Infrastructure.Persistence.AppDbContext db, Guid userId)
    {
        var seeker = JobSeeker.Register(userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        db.JobSeekers.Add(seeker);
        var parsed = BuildParsedResume(seeker.Id);
        db.ParsedResumes.Add(parsed);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return parsed;
    }

    [Fact]
    public async Task Handle_ShouldReturnNull_WhenUserIdIsNull()
    {
        var db = TestAppDbContextFactory.Create();
        var parsed = await SeedOwnedAsync(db, _userId);
        var anon = Substitute.For<ICurrentUser>();
        anon.UserId.Returns((Guid?)null);
        var sut = new GetParsedResumeQueryHandler(db, anon, _failedAccess, FakeDateTimeProvider.Default);

        var result = await sut.Handle(
            new GetParsedResumeQuery(parsed.Id.Value), TestContext.Current.CancellationToken);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ShouldReturnNull_WhenJobSeekerNotFound()
    {
        var db = TestAppDbContextFactory.Create();

        var result = await CreateSut(db).Handle(
            new GetParsedResumeQuery(Guid.NewGuid()), TestContext.Current.CancellationToken);

        result.ShouldBeNull();
    }

    [Fact]
    public async Task Handle_ShouldReturnNull_WhenArtifactNotFound_AndNotLogCrossUser()
    {
        var db = TestAppDbContextFactory.Create();
        var seeker = JobSeeker.Register(_userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        db.JobSeekers.Add(seeker);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await CreateSut(db).Handle(
            new GetParsedResumeQuery(Guid.NewGuid()), TestContext.Current.CancellationToken);

        result.ShouldBeNull();
        _failedAccess.DidNotReceive().LogCrossUserAttempt(
            Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>());
    }

    [Fact]
    public async Task Handle_ShouldReturnNullAndLogCrossUserAttempt_WhenArtifactBelongsToOtherUser()
    {
        var db = TestAppDbContextFactory.Create();
        var otherParsed = await SeedOwnedAsync(db, Guid.NewGuid());
        var self = JobSeeker.Register(_userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        db.JobSeekers.Add(self);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await CreateSut(db).Handle(
            new GetParsedResumeQuery(otherParsed.Id.Value), TestContext.Current.CancellationToken);

        result.ShouldBeNull();
        _failedAccess.Received(1).LogCrossUserAttempt(
            "ParsedResume", otherParsed.Id.Value, _userId, "GetParsedResume");
    }

    [Fact]
    public async Task Handle_ShouldReturnNull_AndNotLogCrossUser_WhenOwnArtifactIsPromoted()
    {
        // A promoted (soft-deleted) artifact is excluded by the global DeletedAt filter from BOTH
        // the owner-scoped find AND the AnyAsync probe → plain null, no false cross-user audit
        // on a legitimate own-promote (the documented endpoint behaviour).
        var db = TestAppDbContextFactory.Create();
        var parsed = await SeedOwnedAsync(db, _userId);
        parsed.Promote(FakeDateTimeProvider.Default).IsSuccess.ShouldBeTrue();
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);

        var result = await CreateSut(db).Handle(
            new GetParsedResumeQuery(parsed.Id.Value), TestContext.Current.CancellationToken);

        result.ShouldBeNull();
        _failedAccess.DidNotReceive().LogCrossUserAttempt(
            Arg.Any<string>(), Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<string>());
    }

    // ===============================================================
    // #1060 PR C — the derived block reason. These reach Tier 2 through
    // FakeContentHydrationInterceptor, which is what the earlier "cannot be unit-tested"
    // docblock got wrong. Integration coverage in GetParsedResumeEndpointTests is the
    // complement, not the substitute: it can only reach states a production IMPORT reaches,
    // and the promotable-yet-pending state below is not one of them.
    // ===============================================================

    private static ParsedResumeContent CleanContent(
        IReadOnlyList<ParsedExperience>? experience = null) =>
        new(
            new ParsedContact("Anna Andersson", "anna@example.com", "070-1234567", "Stockholm"),
            profile: "Erfaren backend-utvecklare.",
            experience: experience ??
                [new ParsedExperience("Backend-utvecklare", "Acme AB", "2021-2024", "raw")],
            education: [new ParsedEducation("KTH", "Civilingenjör", "2015-2020", "raw")],
            skills: ["C#"],
            languages: ["Svenska"]);

    private async Task<ParsedResume> SeedHydratedAsync(
        Infrastructure.Persistence.AppDbContext db, ParsedResumeContent content)
    {
        var seeker = JobSeeker.Register(_userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        db.JobSeekers.Add(seeker);
        var parsed = ParsedResume.Create(
            seeker.Id, "CV_Anna.pdf", "application/pdf", ResumeLanguage.Sv,
            content, "raw text",
            ParseConfidence.FromSections(
            [
                new SectionConfidence(ParsedSectionKind.Contact, SectionConfidenceLevel.Confident, []),
                new SectionConfidence(ParsedSectionKind.Experience, SectionConfidenceLevel.Confident, []),
            ]),
            PersonnummerScanOutcome.None, [], FakeDateTimeProvider.Default).Value;
        db.ParsedResumes.Add(parsed);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        return parsed;
    }

    [Fact]
    public async Task Handle_ShouldReportNoBlockReason_ForAPendingArtifactNothingBlocksAnyMore()
    {
        // §5 Tests: the premise is a PendingReview artifact that the gate now clears, and no
        // IMPORT can produce it — anything promotable gets promoted in the same request. The
        // actor that produces it is the GATE CHANGE: PR B (a72c77e7) retired
        // AutoPromoteBlockReason.UnclassifiedPreamble and narrowed the confidence gate from
        // RequiresManualReview to Failed, so every artifact left pending under the old gates
        // evaluates promotable now and is still sitting in the hub. That actor is a code change
        // rather than a callable method, so what the test asserts is the CURRENT gate's own
        // predicate over this content — which AutoPromoteGateTests pins independently.
        //
        // This is also the only assertion in the suite that a NON-null answer would fail, which
        // makes it the pin for two otherwise-invisible defects: a mapper that hardcodes a reason,
        // and a read path that passes a label the aggregate rejects (an empty label makes
        // Resume.ValidateName fail, and EVERY clean artifact would report IncompleteContent).
        var db = CreateHydratedDb(CleanContent());
        var parsed = await SeedHydratedAsync(db, CleanContent());

        var result = await CreateSut(db).Handle(
            new GetParsedResumeQuery(parsed.Id.Value), TestContext.Current.CancellationToken);

        result.ShouldNotBeNull();
        result.BlockReason.ShouldBeNull();
    }

    // The question is asked for this import: the owner's other import has its file, and that is another file.
    [Fact]
    public async Task Handle_ShouldReportHasOriginal_ForTheImportWhoseFileIsStoredOnly()
    {
        var db = CreateHydratedDb(CleanContent());
        var withFile = await SeedHydratedAsync(db, CleanContent());
        // The user said no to storing a file with a personnummer in it.
        var withoutFile = ParsedResume.Create(
            withFile.JobSeekerId, "CV_Anna.pdf", "application/pdf", ResumeLanguage.Sv,
            CleanContent(), "raw text 811218-9876", withFile.Confidence,
            PersonnummerScanOutcome.FromMatches(PersonnummerScanner.Scan("811218-9876")), [],
            FakeDateTimeProvider.Default).Value;
        db.ParsedResumes.Add(withoutFile);
        db.ResumeFiles.Add(ResumeFile.CaptureOriginal(
            withFile.JobSeekerId, withFile.Id, [1, 2, 3], "application/pdf", "CV_Anna.pdf", byteSize: 3,
            pnrFlagged: false, pnrConsentAt: null, pnrConsentDialogVersion: null, FakeDateTimeProvider.Default).Value);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        var sut = CreateSut(db);

        var stored = await sut.Handle(
            new GetParsedResumeQuery(withFile.Id.Value), TestContext.Current.CancellationToken);
        var notStored = await sut.Handle(
            new GetParsedResumeQuery(withoutFile.Id.Value), TestContext.Current.CancellationToken);

        stored.ShouldNotBeNull().HasOriginal.ShouldBeTrue();
        notStored.ShouldNotBeNull().HasOriginal.ShouldBeFalse();
    }

    // A paragraph over SectionEntry.LinesMaxLength fits no free section, so the job stays where the
    // canonical Resume refuses it.
    [Fact]
    public async Task Handle_ShouldReportIncompleteContent_WhenNeitherTheResumeNorAFreeSectionCanHoldAnEntry()
    {
        var paragraph = new string('a', SectionEntry.LinesMaxLength + 1);
        var content = CleanContent(
            experience: [new ParsedExperience("Backend-utvecklare", null, "2021-2024", $"Backend-utvecklare\n2021-2024\n{paragraph}",
                Description: paragraph, SectionHeading: "Arbetslivserfarenhet")]);
        var db = CreateHydratedDb(content);
        var parsed = await SeedHydratedAsync(db, content);

        var result = await CreateSut(db).Handle(
            new GetParsedResumeQuery(parsed.Id.Value), TestContext.Current.CancellationToken);

        result.ShouldNotBeNull();
        result.BlockReason.ShouldBe(nameof(AutoPromoteBlockReason.IncompleteContent));
    }

    // #2357: the read path asks the same evaluation as the write path, so a job with no employer beside
    // one the Domain can build reports no block reason here either.
    [Fact]
    public async Task Handle_ShouldReportNoBlockReason_WhenAnotherJobKeepsTheCvBuildable()
    {
        var content = CleanContent(
            experience:
            [
                new ParsedExperience("Backend-utvecklare", "Acme AB", "2021-2024", "Acme AB, 2021-2024",
                    SectionHeading: "Arbetslivserfarenhet"),
                new ParsedExperience("Backend-utvecklare", null, "2019-2021", "raw", SectionHeading: "Arbetslivserfarenhet"),
            ]);
        var db = CreateHydratedDb(content);
        var parsed = await SeedHydratedAsync(db, content);

        var result = await CreateSut(db).Handle(
            new GetParsedResumeQuery(parsed.Id.Value), TestContext.Current.CancellationToken);

        result.ShouldNotBeNull();
        result.BlockReason.ShouldBeNull();
    }
}
