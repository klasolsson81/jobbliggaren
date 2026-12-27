using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0147, amendment 2026-12-23 (#2516) - the general years of experience are gone from the profile, and
    /// <see cref="RemoveSql"/> removes the stored ones: the <c>ExperienceYears</c> key of the
    /// <c>job_seekers.match_preferences</c> jsonb. The column stays, so no DDL runs.
    ///
    /// <para>
    /// Every other key is left as it is, the years per occupation (<c>PreferredOccupationExperience</c>) included.
    /// Soft-deleted accounts are covered too. A second run changes nothing. A container of the previous version reads a
    /// row without the key as "not stated", so it keeps working against the migrated rows.
    /// </para>
    ///
    /// <para>
    /// <b>Down() is an intentional no-op:</b> the numbers cannot be restored.
    /// </para>
    /// </summary>
    public partial class RemoveGeneralExperienceYears : Migration
    {
        // The exact statement this migration runs, exposed so the Testcontainers suite runs the real SQL and not a twin
        // of it (precedent: KeepLastMatchConsentWithdrawalAndPurgeWithdrawnMatches.PurgeSql).
        internal const string RemoveSql =
            """
            UPDATE job_seekers
            SET match_preferences = match_preferences - 'ExperienceYears'
            WHERE match_preferences ? 'ExperienceYears';
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(RemoveSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentional no-op, see the class summary.
        }
    }
}
