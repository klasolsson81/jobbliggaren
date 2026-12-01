using System.Reflection;
using Jobbliggaren.Infrastructure.Resumes.Replay;
using Shouldly;

namespace Jobbliggaren.Application.UnitTests.Resumes.Replay;

// The two statements decide what a replay may read, on plain columns and before any decryption.
public class CvImportReplaySqlTests
{
    private static readonly string[] Statements = [CvImportReplaySql.Cohort, CvImportReplaySql.SealedContent];

    [Theory]
    [InlineData("raw_text")]
    [InlineData("parsed_content_enc")]
    [InlineData("file_name")]
    [InlineData("source_file_name")]
    public void NoStatement_NamesAColumnThatHoldsCvTextOrAFileName(string column)
    {
        foreach (var statement in Statements)
            statement.ShouldNotContain(column);
    }

    // security-auditor's condition on the read of a file's bytes: it applies the rule the cohort read
    // applied, from the same source and not from a copy.
    [Theory]
    [InlineData("Exclusion")]
    [InlineData("Source")]
    public void BothStatements_UseTheOneDefinitionOfWhichFileIsEligible(string fragmentName)
    {
        var fragment = (string)typeof(CvImportReplaySql)
            .GetField(fragmentName, BindingFlags.NonPublic | BindingFlags.Static)
            .ShouldNotBeNull()
            .GetRawConstantValue()!;

        fragment.ShouldNotBeNullOrWhiteSpace();
        foreach (var statement in Statements)
            statement.ShouldContain(fragment);
    }

    [Fact]
    public void TheExclusions_ArePersonnummerFlagDiscardedParseMissingOwnerAndDeletingOwner_InThatOrder()
    {
        var cohort = CvImportReplaySql.Cohort;

        var order = new[]
        {
            cohort.IndexOf("WHEN f.pnr_flagged THEN 1", StringComparison.Ordinal),
            cohort.IndexOf("WHEN p.status = @discarded THEN 2", StringComparison.Ordinal),
            cohort.IndexOf("WHEN js.id IS NULL THEN 3", StringComparison.Ordinal),
            cohort.IndexOf("WHEN js.deleted_at IS NOT NULL THEN 4", StringComparison.Ordinal),
        };

        order.ShouldAllBe(index => index >= 0);
        order.ShouldBe(order.Order());
        cohort.ShouldContain("WHERE f.created_at <= @cutoff");
    }

    [Fact]
    public void TheCohortStatement_ReturnsNoIdForAnExcludedFile()
    {
        CvImportReplaySql.Cohort.ShouldContain("CASE WHEN c.exclusion = 0 THEN c.file_id END");
        CvImportReplaySql.Cohort.ShouldContain("CASE WHEN c.exclusion = 0 THEN c.owner_id END");
    }

    [Fact]
    public void TheContentStatement_SelectsTheSealedBytesOfOneOwnersOneEligibleFile()
    {
        var content = CvImportReplaySql.SealedContent;

        content.TrimStart().ShouldStartWith("SELECT f.content");
        content.ShouldContain("AND f.id = @file_id");
        content.ShouldContain("AND f.job_seeker_id = @owner_id");
        content.TrimEnd().ShouldEndWith("= 0");
    }

    [Fact]
    public void EveryParameterAStatementNames_IsOneTheReadersBind()
    {
        string[] bound =
        [
            CvImportReplaySql.CutoffParameter, CvImportReplaySql.DiscardedParameter,
            CvImportReplaySql.FileIdParameter, CvImportReplaySql.OwnerIdParameter,
        ];

        foreach (var statement in Statements)
        {
            var named = System.Text.RegularExpressions.Regex.Matches(statement, "@([a-z_]+)")
                .Select(match => match.Groups[1].Value)
                .Distinct();
            named.ShouldBeSubsetOf(bound);
        }
    }
}
