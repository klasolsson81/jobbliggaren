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
/// <para><see cref="StoredSkillsOffered"/> is a reported yes/no of the cohort statement only. It never
/// decides which file is eligible, so it is in neither <see cref="Exclusion"/> nor
/// <see cref="Source"/>.</para>
/// </summary>
internal static class CvImportReplaySql
{
    internal const string CutoffParameter = "cutoff";
    internal const string DiscardedParameter = "discarded";
    internal const string FileIdParameter = "file_id";
    internal const string OwnerIdParameter = "owner_id";
    internal const string NeverProposedParameter = "never_proposed";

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

    /// <summary>
    /// Whether the stored <c>skill_proposals</c> hold a concept the never-proposed artefact does not
    /// list (K3 (A)): what the read of stored proposals offers from that row. The comparison is the
    /// import's own, ordinal and exact (CvImportReplayStoredSkillsTests). Anything that is no array, and
    /// an element that names no concept, reads false. <c>IS NOT TRUE</c>, so that a parameter that is
    /// null or holds a null reads a well-formed row as offered and never every row as empty.
    /// </summary>
    internal const string StoredSkillsOffered = """
        CASE WHEN jsonb_typeof(p.skill_proposals) = 'array'
             THEN EXISTS (SELECT 1
                          FROM jsonb_array_elements(p.skill_proposals) AS proposal(element)
                          WHERE jsonb_typeof(proposal.element -> 'conceptId') = 'string'
                            AND ((proposal.element ->> 'conceptId') COLLATE "C"
                                 = ANY (@never_proposed)) IS NOT TRUE)
             ELSE false END
        """;

    /// <summary>
    /// One row per stored original at the cutoff, in one statement and so one snapshot. An excluded
    /// file's row carries its exclusion and no id. PostgreSQL does not fix the evaluation order inside
    /// an AND, hence the CASE around jsonb_array_length and jsonb_array_elements.
    /// </summary>
    internal const string Cohort = $"""
        SELECT c.exclusion,
               CASE WHEN c.exclusion = 0 THEN c.file_id END AS file_id,
               CASE WHEN c.exclusion = 0 THEN c.owner_id END AS owner_id,
               CASE WHEN c.exclusion = 0 THEN c.content_type END AS content_type,
               c.has_parse_row,
               c.stored_skills_offered,
               c.occupations_non_empty
        FROM (
            SELECT {Exclusion} AS exclusion,
                   f.id AS file_id,
                   f.job_seeker_id AS owner_id,
                   f.content_type,
                   p.id IS NOT NULL AS has_parse_row,
                   {StoredSkillsOffered} AS stored_skills_offered,
                   CASE WHEN jsonb_typeof(p.occupation_proposals) = 'array'
                        THEN jsonb_array_length(p.occupation_proposals) > 0 ELSE false END AS occupations_non_empty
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
