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
            CvImportReplaySql.NeverProposedSkillsParameter, CvImportReplaySql.NeverProposedOccupationsParameter,
        ], ignoreOrder: true);
        Named(CvImportReplaySql.SealedContent).ShouldBe(
        [
            CvImportReplaySql.CutoffParameter, CvImportReplaySql.DiscardedParameter,
            CvImportReplaySql.FileIdParameter, CvImportReplaySql.OwnerIdParameter,
        ], ignoreOrder: true);
    }

    // The column, its predicate and the parameter that carries the ids that are never proposed.
    public static TheoryData<string, string, string> StoredSides => new()
    {
        {
            "skill_proposals", CvImportReplaySql.StoredSkillsOffered, CvImportReplaySql.NeverProposedSkillsParameter
        },
        {
            "occupation_proposals", CvImportReplaySql.StoredOccupationsOffered,
            CvImportReplaySql.NeverProposedOccupationsParameter
        },
    };

    // The stored proposals are judged against what is never proposed as a reported yes/no of the cohort
    // statement. Which file is opened never depends on it.
    [Theory]
    [MemberData(nameof(StoredSides))]
    public void AStoredSidesPredicate_IsInTheCohortStatement_AndInNoFragmentThatDecidesEligibility(
        string column, string predicate, string parameter)
    {
        CvImportReplaySql.Cohort.ShouldContain(predicate);

        foreach (var fragmentName in new[] { "Exclusion", "Source" })
        {
            var fragment = (string)typeof(CvImportReplaySql)
                .GetField(fragmentName, BindingFlags.NonPublic | BindingFlags.Static)
                .ShouldNotBeNull()
                .GetRawConstantValue()!;
            fragment.ShouldNotContain(parameter);
        }

        CvImportReplaySql.SealedContent.ShouldNotContain(parameter);
        CvImportReplaySql.SealedContent.ShouldNotContain(column);
    }

    [Theory]
    [MemberData(nameof(StoredSides))]
    public void AStoredSidesPredicate_GuardsANonArray_AndReadsAnUnknownComparisonAsOffered(
        string column, string predicate, string parameter)
    {
        predicate.TrimStart().ShouldStartWith($"CASE WHEN jsonb_typeof(p.{column}) = 'array'");
        predicate.TrimEnd().ShouldEndWith("ELSE false END");
        predicate.ShouldContain($"= ANY (@{parameter})) IS NOT TRUE");
        predicate.ShouldNotContain("jsonb_array_length");
    }

    // One yes/no per file: the raw emptiness of a stored list is not read beside its predicate, because the
    // two together would say of one file that it held never-proposed ones only.
    [Theory]
    [MemberData(nameof(StoredSides))]
    public void TheCohortStatement_ReadsAStoredListThroughItsPredicateOnly(
        string column, string predicate, string parameter)
    {
        var withoutThePredicate = CvImportReplaySql.Cohort.Replace(predicate, string.Empty, StringComparison.Ordinal);

        withoutThePredicate.ShouldNotContain(column);
        withoutThePredicate.ShouldNotContain("@" + parameter);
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
            "stored_occupations_offered",
        ]);
    }

    private static string[] Named(string statement) =>
    [
        .. System.Text.RegularExpressions.Regex.Matches(statement, "@([a-z_]+)")
            .Select(match => match.Groups[1].Value)
            .Distinct(),
    ];
}
