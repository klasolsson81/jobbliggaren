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

    // Each statement's own set, so a predicate that drifted into the shared fragments would fail here.
    [Fact]
    public void EachStatement_NamesExactlyTheParametersItsReaderBinds()
    {
        Named(CvImportReplaySql.Cohort).ShouldBe(
        [
            CvImportReplaySql.CutoffParameter, CvImportReplaySql.DiscardedParameter,
            CvImportReplaySql.NeverProposedParameter,
        ], ignoreOrder: true);
        Named(CvImportReplaySql.SealedContent).ShouldBe(
        [
            CvImportReplaySql.CutoffParameter, CvImportReplaySql.DiscardedParameter,
            CvImportReplaySql.FileIdParameter, CvImportReplaySql.OwnerIdParameter,
        ], ignoreOrder: true);
    }

    // The stored skill proposals are judged against the never-proposed concepts (K3 (A)) as a reported
    // yes/no of the cohort statement. Which file is opened never depends on it.
    [Fact]
    public void TheStoredSkillsPredicate_IsInTheCohortStatement_AndInNoFragmentThatDecidesEligibility()
    {
        CvImportReplaySql.Cohort.ShouldContain(CvImportReplaySql.StoredSkillsOffered);

        foreach (var fragmentName in new[] { "Exclusion", "Source" })
        {
            var fragment = (string)typeof(CvImportReplaySql)
                .GetField(fragmentName, BindingFlags.NonPublic | BindingFlags.Static)
                .ShouldNotBeNull()
                .GetRawConstantValue()!;
            fragment.ShouldNotContain(CvImportReplaySql.NeverProposedParameter);
        }

        CvImportReplaySql.SealedContent.ShouldNotContain(CvImportReplaySql.NeverProposedParameter);
        CvImportReplaySql.SealedContent.ShouldNotContain("skill_proposals");
    }

    [Fact]
    public void TheStoredSkillsPredicate_GuardsANonArray_AndReadsAnUnknownComparisonAsOffered()
    {
        var predicate = CvImportReplaySql.StoredSkillsOffered;

        predicate.TrimStart().ShouldStartWith("CASE WHEN jsonb_typeof(p.skill_proposals) = 'array'");
        predicate.TrimEnd().ShouldEndWith("ELSE false END");
        predicate.ShouldContain("= ANY (@never_proposed)) IS NOT TRUE");
        predicate.ShouldNotContain("jsonb_array_length");
    }

    // One yes/no per file: the raw emptiness of the stored skill proposals is not read beside the
    // predicate, because the two together would say of one file that it held such concepts only.
    [Fact]
    public void TheCohortStatement_ReadsTheStoredSkillProposalsThroughThePredicateOnly()
    {
        var withoutThePredicate = CvImportReplaySql.Cohort.Replace(
            CvImportReplaySql.StoredSkillsOffered, string.Empty, StringComparison.Ordinal);

        withoutThePredicate.ShouldNotContain("skill_proposals");
        withoutThePredicate.ShouldContain("occupation_proposals");
    }

    // The statement hands the process seven columns. CvImportReplayStoredSkillsTests reads the same
    // list off PostgreSQL's own row description, which is the binding pin; this one runs at pre-commit.
    [Fact]
    public void TheCohortStatement_SelectsSevenColumns()
    {
        var cohort = CvImportReplaySql.Cohort;
        var outerSelect = cohort[..cohort.IndexOf("FROM (", StringComparison.Ordinal)];

        string[] columns =
        [
            .. System.Text.RegularExpressions.Regex
                .Matches(outerSelect, @"(?:AS |c\.)([a-z_]+),?\s*$", System.Text.RegularExpressions.RegexOptions.Multiline)
                .Select(match => match.Groups[1].Value),
        ];

        columns.ShouldBe(
        [
            "exclusion", "file_id", "owner_id", "content_type", "has_parse_row", "stored_skills_offered",
            "occupations_non_empty",
        ]);
    }

    private static string[] Named(string statement) =>
    [
        .. System.Text.RegularExpressions.Regex.Matches(statement, "@([a-z_]+)")
            .Select(match => match.Groups[1].Value)
            .Distinct(),
    ];
}
