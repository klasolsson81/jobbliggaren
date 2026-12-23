namespace Jobbliggaren.Infrastructure.Resumes.Replay;

/// <summary>
/// The two statements of the counts-only replay (#2365, ADR 0197). Which stored original is eligible is
/// decided here, on plain columns, before anything is decrypted.
///
/// <para><see cref="Exclusion"/> and <see cref="Source"/> are each written once and used by both
/// statements, so the read of a file's bytes applies the very rule the cohort read applied, and a file
/// that stopped being eligible in between is not opened.</para>
///
/// <para>Neither statement names a column that holds CV text or a file name
/// (CvImportReplaySqlTests).</para>
///
/// <para><see cref="StoredSkillsOffered"/> and <see cref="StoredOccupationsOffered"/> are each a reported
/// yes/no of the cohort statement only. They never decide which file is eligible, so they are in neither
/// <see cref="Exclusion"/> nor <see cref="Source"/>.</para>
/// </summary>
internal static class CvImportReplaySql
{
    internal const string CutoffParameter = "cutoff";
    internal const string DiscardedParameter = "discarded";
    internal const string FileIdParameter = "file_id";
    internal const string OwnerIdParameter = "owner_id";
    internal const string NeverProposedSkillsParameter = "never_proposed_skills";
    internal const string NeverProposedOccupationsParameter = "never_proposed_occupations";

    internal const int Eligible = 0;
    internal const int ExcludedPnrFlagged = 1;
    internal const int ExcludedDiscardedParse = 2;
    internal const int ExcludedOwnerMissing = 3;
    internal const int ExcludedOwnerDeleting = 4;

    // The exclusions in precedence order, so each file falls under exactly one value. A
    // personnummer-flagged original is stored on a consent that does not cover this read.
    private const string Exclusion = """
        CASE WHEN f.pnr_flagged THEN 1
             WHEN p.status = @discarded THEN 2
             WHEN js.id IS NULL THEN 3
             WHEN js.deleted_at IS NOT NULL THEN 4
             ELSE 0 END
        """;

    // parsed_resumes is joined without its soft-delete filter: a discarded or promoted parse row is
    // soft-deleted, and it is still the row the import wrote.
    private const string Source = """
        FROM resume_files f
        LEFT JOIN parsed_resumes p ON p.id = f.parsed_resume_id
        LEFT JOIN job_seekers js ON js.id = f.job_seeker_id
        WHERE f.created_at <= @cutoff
        """;

    /// <summary>Whether the stored <c>skill_proposals</c> hold a concept that may be proposed (K3 (A)).</summary>
    internal static readonly string StoredSkillsOffered = Offered("skill_proposals", NeverProposedSkillsParameter);

    /// <summary>Whether the stored <c>occupation_proposals</c> hold a group that may be proposed
    /// (<c>ProposableOccupations</c>).</summary>
    internal static readonly string StoredOccupationsOffered =
        Offered("occupation_proposals", NeverProposedOccupationsParameter);

    /// <summary>
    /// Whether a stored list holds a concept the bound never-proposed ids do not. The comparison is the
    /// import's own, ordinal and exact (CvImportReplayStoredSkillsTests, CvImportReplayStoredOccupationsTests).
    /// Anything that is no array, and an element that names no concept, reads false. <c>IS NOT TRUE</c>, so
    /// that a parameter that is null or holds a null never reads every row as empty.
    /// </summary>
    private static string Offered(string column, string neverProposedParameter) => $"""
        CASE WHEN jsonb_typeof(p.{column}) = 'array'
             THEN EXISTS (SELECT 1
                          FROM jsonb_array_elements(p.{column}) AS proposal(element)
                          WHERE jsonb_typeof(proposal.element -> 'conceptId') = 'string'
                            AND ((proposal.element ->> 'conceptId') COLLATE "C"
                                 = ANY (@{neverProposedParameter})) IS NOT TRUE)
             ELSE false END
        """;

    /// <summary>
    /// One row per stored original at the cutoff, in one statement and so one snapshot. An excluded
    /// file's row carries its exclusion and no id. PostgreSQL does not fix the evaluation order inside
    /// an AND, hence the CASE around jsonb_array_elements.
    /// </summary>
    internal static readonly string Cohort = $"""
        SELECT c.exclusion,
               CASE WHEN c.exclusion = 0 THEN c.file_id END AS file_id,
               CASE WHEN c.exclusion = 0 THEN c.owner_id END AS owner_id,
               CASE WHEN c.exclusion = 0 THEN c.content_type END AS content_type,
               c.has_parse_row,
               c.stored_skills_offered,
               c.stored_occupations_offered
        FROM (
            SELECT {Exclusion} AS exclusion,
                   f.id AS file_id,
                   f.job_seeker_id AS owner_id,
                   f.content_type,
                   p.id IS NOT NULL AS has_parse_row,
                   {StoredSkillsOffered} AS stored_skills_offered,
                   {StoredOccupationsOffered} AS stored_occupations_offered
            {Source}
        ) c
        ORDER BY c.owner_id, c.file_id
        """;

    /// <summary>The sealed bytes of one file, if it is still eligible. No row means it is not opened.</summary>
    internal const string SealedContent = $"""
        SELECT f.content
        {Source}
          AND f.id = @file_id
          AND f.job_seeker_id = @owner_id
          AND {Exclusion} = 0
        """;
}
