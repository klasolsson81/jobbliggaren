using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0208 (#2138) - <c>NotificationConsentLastWithdrawnAt</c> lives in the <c>job_seekers.preferences</c> jsonb, so
    /// the model snapshot moves and no DDL runs. The one data step is <see cref="PurgeSql"/>: a withdrawal of the
    /// background-match consent now deletes the user's stored matches, and this deletes the rows that withdrawals from
    /// before that rule left behind.
    ///
    /// <para>
    /// <b>The predicate</b> is the negation of <c>NotificationConsent.BackgroundMatch</c>, read on the owner's row, for a
    /// soft-deleted account as well. A row whose owner has no <c>job_seekers</c> row is not touched. A second run deletes
    /// nothing.
    /// </para>
    ///
    /// <para>
    /// <b>Down() is an intentional no-op:</b> the rows cannot be restored, and the consent they rested on is withdrawn.
    /// </para>
    /// </summary>
    public partial class KeepLastMatchConsentWithdrawalAndPurgeWithdrawnMatches : Migration
    {
        // SPOT: the exact statement this migration runs, exposed so the Testcontainers suite runs the real SQL and not
        // a twin of it (precedent: PurgeStaleGradeGateMatches.PurgeSql).
        internal const string PurgeSql =
            """
            DO $$
            DECLARE
                deleted_count integer;
            BEGIN
                DELETE FROM user_job_ad_matches m
                USING job_seekers js
                WHERE js.user_id = m.user_id
                  AND ((js.preferences->>'BackgroundMatchNotificationsEnabled')::boolean IS NOT TRUE
                       OR js.preferences->>'NotificationConsentWithdrawnAt' IS NOT NULL);

                GET DIAGNOSTICS deleted_count = ROW_COUNT;
                RAISE NOTICE '#2138 withdrawn-consent purge (KeepLastMatchConsentWithdrawalAndPurgeWithdrawnMatches): deleted % row(s) from user_job_ad_matches whose owner has no background-match consent.', deleted_count;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(PurgeSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentional no-op, see the class summary.
        }
    }
}
