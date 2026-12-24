using System.Security.Cryptography;
using System.Text;
using Jobbliggaren.Application.JobAds.Abstractions;
using Jobbliggaren.Application.Resumes.Common;
using Jobbliggaren.Domain.Resumes.Parsing;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Common;

// #2365: which occupations may be proposed from a CV.
public class ProposableOccupationsTests
{
    // SHA-256 over the never-proposed group ids, the role names without a trade and the listed names and words,
    // each list sorted ordinally, joined by a line feed.
    private const string RecordedRule = "4CFB62ECD5B7F5D2A14E106FDD7DAB688982431F3F4C5AD2416B594D82AC6C20";

    public static TheoryData<string, string> TheGroups => new()
    {
        { "2L2s_EU8_PzR", "Präster" },
        { "x5rn_vga_gRK", "Pastorer m.fl." },
        { "wzeq_No2_LF1", "Diakoner" },
        { "x9mo_1VH_Rps", "Chefer och ledare inom trossamfund" },
        { "qVHD_Hj5_PXh", "Politiker" },
        { "ajwx_FvL_YuY", "Chefstjänstemän i intresseorganisationer" },
    };

    [Theory]
    [MemberData(nameof(TheGroups))]
    public void AGuardedGroup_IsNeverProposed_NowOrFromAnEarlierImport(string group, string label)
    {
        ProposableOccupations.MayPropose(
            new OccupationCandidate(group, label, OccupationMatchKind.ExactOccupationName, "Påhittat yrke")).ShouldBeFalse();
        ProposableOccupations.MayPropose(new ProposedOccupation(group, label, "Påhittat yrke")).ShouldBeFalse();
    }

    // An import before 2026-12-24 stored the group with the name it matched.
    [Fact]
    public void AStoredProposalThatCitesAListedTitle_IsLeftOut_AndTheRestOfItsGroupIsNot()
    {
        ProposableOccupations.MayPropose(
            new ProposedOccupation("df9D_e6y_61z", "Fastighetsskötare", "Kyrkvaktmästare")).ShouldBeFalse();
        ProposableOccupations.MayPropose(
            new ProposedOccupation("vPP6_rsw_dck", "Planerare och utredare m.fl.", "Ombudsman")).ShouldBeFalse();
        ProposableOccupations.MayPropose(
            new ProposedOccupation("7fNG_sve_JWU", "Skötare", "Brukarspecialist")).ShouldBeFalse();
        ProposableOccupations.MayPropose(
            new ProposedOccupation("df9D_e6y_61z", "Fastighetsskötare", "Fastighetsskötare")).ShouldBeTrue();
        ProposableOccupations.MayPropose(
            new ProposedOccupation("7fNG_sve_JWU", "Skötare", "Mentalskötare")).ShouldBeTrue();
    }

    [Fact]
    public void AnyOtherOccupation_MayBeProposed()
    {
        ProposableOccupations.MayPropose(new OccupationCandidate(
            "shkw_ojo_UL2", "Fordonsmontörer", OccupationMatchKind.ExactOccupationName, "Fordonsmontör")).ShouldBeTrue();
        ProposableOccupations.MayPropose(
            new ProposedOccupation("shkw_ojo_UL2", "Fordonsmontörer", "Fordonsmontör")).ShouldBeTrue();
    }

    // The rule decides which groups an unchanged CV is proposed, so its digest is a key of the replay's
    // occupation boundary (ADR 0197, docs/runbooks/cv-import-replay.md). A change here is a new boundary, and
    // security-auditor reads a change of the groups.
    [Fact]
    public void TheRule_IsTheRecordedOne()
    {
        string[] values =
        [
            .. ProposableOccupations.NeverProposedGroups.Order(StringComparer.Ordinal),
            .. RoleNamesWithoutATrade.Names.Order(StringComparer.Ordinal),
            .. NeverProposedOccupations.Titles.Order(StringComparer.Ordinal),
        ];

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values)))).ShouldBe(RecordedRule);
    }
}
