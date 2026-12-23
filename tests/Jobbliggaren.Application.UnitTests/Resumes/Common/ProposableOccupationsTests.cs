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
    // SHA-256 over the never-proposed group ids and the role names without a trade, each list sorted ordinally,
    // joined by a line feed.
    private const string RecordedRule = "DF888144E76E8B547D16D55DBF31C1D9F4A954049D0CB4B2E66672246CBB5348";

    public static TheoryData<string, string> TheReligiousOffices => new()
    {
        { "2L2s_EU8_PzR", "Präster" },
        { "x5rn_vga_gRK", "Pastorer m.fl." },
        { "wzeq_No2_LF1", "Diakoner" },
        { "x9mo_1VH_Rps", "Chefer och ledare inom trossamfund" },
    };

    [Theory]
    [MemberData(nameof(TheReligiousOffices))]
    public void AReligiousOffice_IsNeverProposed_NowOrFromAnEarlierImport(string group, string label)
    {
        ProposableOccupations.MayPropose(
            new OccupationCandidate(group, label, OccupationMatchKind.ExactOccupationName, "Påhittat yrke")).ShouldBeFalse();
        ProposableOccupations.MayPropose(new ProposedOccupation(group, label, "Påhittat yrke")).ShouldBeFalse();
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
        ];

        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', values)))).ShouldBe(RecordedRule);
    }
}
