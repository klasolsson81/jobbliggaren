using Jobbliggaren.Application.Common.Abstractions;
using Jobbliggaren.Application.Resumes.Queries.GetCvProposalSource;
using Jobbliggaren.Application.UnitTests.Common;
using Jobbliggaren.Domain.JobSeekers;
using Jobbliggaren.Domain.Privacy;
using Jobbliggaren.Domain.Resumes;
using Jobbliggaren.Domain.Resumes.Files;
using Jobbliggaren.Domain.Resumes.Parsing;
using Jobbliggaren.Infrastructure.Taxonomy;
using NSubstitute;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Queries;

/// <summary>
/// #2369. Which import counts is pinned against real Postgres by <c>GetCvProposalSourceEndpointTests</c>.
/// Here: the signed-out caller, and the states no endpoint can produce any more: a row stored before the
/// never-proposed skills (K3 (A)), or before a role name stopped proposing an occupation.
/// </summary>
public class GetCvProposalSourceQueryHandlerTests
{
    private readonly ICurrentUser _currentUser = Substitute.For<ICurrentUser>();
    private readonly Guid _userId = Guid.NewGuid();

    public GetCvProposalSourceQueryHandlerTests() => _currentUser.UserId.Returns(_userId);

    private GetCvProposalSourceQueryHandler CreateSut(Infrastructure.Persistence.AppDbContext db) =>
        new(db, _currentUser, NeverProposedSkillConceptsLoader.Load());

    private async Task SeedPendingAsync(
        Infrastructure.Persistence.AppDbContext db,
        IReadOnlyList<ProposedSkill> skillProposals,
        params ProposedOccupation[] occupationProposals)
    {
        var seeker = JobSeeker.Register(
            _userId, TermsAcceptance.AcceptCurrent(FakeDateTimeProvider.Default), FakeDateTimeProvider.Default).Value;
        db.JobSeekers.Add(seeker);
        db.ParsedResumes.Add(ParsedResume.Create(
            seeker.Id, "cv.pdf", "application/pdf", ResumeLanguage.Sv, ParsedResumeContent.Empty, "text",
            ParseConfidence.Failed(ParseFallbackReason.ExtractionFailed), PersonnummerScanOutcome.None,
            occupationProposals,
            FakeDateTimeProvider.Default, skillProposals).Value);
        await db.SaveChangesAsync(TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task Handle_ShouldReturnNull_WhenUserIdIsNull()
    {
        var db = TestAppDbContextFactory.Create();
        await SeedPendingAsync(db, []);
        _currentUser.UserId.Returns((Guid?)null);

        var result = await CreateSut(db).Handle(
            new GetCvProposalSourceQuery(), TestContext.Current.CancellationToken);

        result.ShouldBeNull();
    }

    // A scan that was stored before such a file stopped being stored (#2556).
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Handle_ShouldSayThatTheFileCanBeStored_WhenAnUnreadFileIsStored(bool stored)
    {
        var db = TestAppDbContextFactory.Create();
        await SeedPendingAsync(db, []);
        if (stored)
        {
            var import = db.ParsedResumes.Single();
            db.ResumeFiles.Add(ResumeFile.CaptureOriginal(
                import.JobSeekerId, import.Id, [1], "application/pdf", "cv.pdf", byteSize: 1, pnrFlagged: false,
                pnrConsentAt: null, pnrConsentDialogVersion: null, FakeDateTimeProvider.Default).Value);
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var result = await CreateSut(db).Handle(
            new GetCvProposalSourceQuery(), TestContext.Current.CancellationToken);

        result.ShouldNotBeNull().CanStoreOriginal.ShouldBe(stored);
    }

    [Fact]
    public async Task Handle_ShouldNotAnnounceSkills_WhenEveryStoredOneIsNeverProposed()
    {
        var db = TestAppDbContextFactory.Create();
        await SeedPendingAsync(db, [new ProposedSkill("43Qr_j5v_RHo", "politik")]);

        var result = await CreateSut(db).Handle(
            new GetCvProposalSourceQuery(), TestContext.Current.CancellationToken);

        result.ShouldNotBeNull().HasSkillProposals.ShouldBeFalse();
    }

    [Fact]
    public async Task Handle_ShouldAnnounceSkills_WhenOneStoredOneMayBeProposed()
    {
        var db = TestAppDbContextFactory.Create();
        await SeedPendingAsync(
            db, [new ProposedSkill("43Qr_j5v_RHo", "politik"), new ProposedSkill("rPUY_2rX_2yN", "C#")]);

        var result = await CreateSut(db).Handle(
            new GetCvProposalSourceQuery(), TestContext.Current.CancellationToken);

        result.ShouldNotBeNull().HasSkillProposals.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Pz9M_srJ_Lc9", "Teamledare", false)]
    [InlineData("Pz9M_srJ_Lc9", "Försäljningschef", true)]
    [InlineData("x9mo_1VH_Rps", "Kyrkoherde", false)]
    public async Task Handle_ShouldAnnounceOccupations_OnlyWhenAStoredOneMayBeProposed(
        string group, string matchedOn, bool expected)
    {
        var db = TestAppDbContextFactory.Create();
        await SeedPendingAsync(
            db, [], new ProposedOccupation(group, "Påhittad etikett", matchedOn, 21));

        var result = await CreateSut(db).Handle(
            new GetCvProposalSourceQuery(), TestContext.Current.CancellationToken);

        result.ShouldNotBeNull().HasOccupationProposals.ShouldBe(expected);
    }
}
