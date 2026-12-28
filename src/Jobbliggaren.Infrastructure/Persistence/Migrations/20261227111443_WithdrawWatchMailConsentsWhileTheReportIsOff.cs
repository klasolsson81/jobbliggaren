using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0164 (#1665) - turning the e-mail consent or the periodic report off now also withdraws the consents to mail
    /// about followed companies and about Branschbevakningar. This withdraws the ones that still stand on a row where
    /// either was turned off, or never on, before that rule. It moves data only: no DDL, and the model is unchanged.
    ///
    /// <para>
    /// <b>The predicate</b> is <c>NotificationConsent.FollowedCompany</c> or <c>NotificationConsent.CriterionAdMail</c> on a
    /// row where <c>NotificationConsent.NotificationMail</c> does not hold or <c>PeriodicReportMailOffAt</c> is set, for a
    /// soft-deleted account as well. The withdrawal stamp is the migration's own time. No other key is written, and no
    /// audit row: the service ended these consents, not the user.
    /// </para>
    ///
    /// <para>
    /// The accounts are counted before and after under a lock that keeps writers out, and the migration fails unless the
    /// second count is 0. A second run changes nothing. The counts go to the database's own log with <c>RAISE LOG</c>: a
    /// <c>NOTICE</c> reaches no log in production.
    /// </para>
    ///
    /// <para>
    /// <b>Down() is an intentional no-op:</b> a consent that was ended is given again only by the user.
    /// </para>
    /// </summary>
    public partial class WithdrawWatchMailConsentsWhileTheReportIsOff : Migration
    {
        private const string FollowStands =
            """
            ((preferences->>'FollowedCompanyNotificationsEnabled')::boolean IS TRUE
             AND preferences->>'FollowedCompanyNotificationConsentWithdrawnAt' IS NULL)
            """;

        private const string CriterionStands =
            """
            ((preferences->>'CriterionAdMailConsentEnabled')::boolean IS TRUE
             AND preferences->>'CriterionAdMailConsentWithdrawnAt' IS NULL)
            """;

        private const string ReportCannotBeMailed =
            """
            ((preferences->>'NotificationMailConsentEnabled')::boolean IS NOT TRUE
             OR preferences->>'NotificationMailConsentWithdrawnAt' IS NOT NULL
             OR preferences->>'PeriodicReportMailOffAt' IS NOT NULL)
            """;

        /// <summary>The accounts this ends a consent for. A constant so that a counts-only read can quote it.</summary>
        internal const string Predicate = $"{ReportCannotBeMailed} AND ({FollowStands} OR {CriterionStands})";

        // SPOT: the exact statement this migration runs, exposed so the Testcontainers suite runs the real SQL and not
        // a twin of it (precedent: PurgeStaleGradeGateMatches.PurgeSql). The stamp is UTC with an explicit +00:00, the
        // shape the owned-JSON writer gives every other stamp in the document.
        internal const string WithdrawSql =
            $$"""
            DO $$
            DECLARE
                stamp constant jsonb := to_jsonb(to_char(now() AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US') || '+00:00');
                before_count integer;
                follow_count integer;
                criterion_count integer;
                after_count integer;
            BEGIN
                LOCK TABLE job_seekers IN SHARE ROW EXCLUSIVE MODE;

                SELECT count(*) INTO before_count FROM job_seekers WHERE {{Predicate}};

                UPDATE job_seekers
                SET preferences = preferences || jsonb_build_object(
                    'FollowedCompanyNotificationsEnabled', false,
                    'FollowedCompanyNotificationConsentWithdrawnAt', stamp)
                WHERE {{ReportCannotBeMailed}} AND {{FollowStands}};
                GET DIAGNOSTICS follow_count = ROW_COUNT;

                UPDATE job_seekers
                SET preferences = preferences || jsonb_build_object(
                    'CriterionAdMailConsentEnabled', false,
                    'CriterionAdMailConsentWithdrawnAt', stamp)
                WHERE {{ReportCannotBeMailed}} AND {{CriterionStands}};
                GET DIAGNOSTICS criterion_count = ROW_COUNT;

                SELECT count(*) INTO after_count FROM job_seekers WHERE {{Predicate}};
                IF after_count <> 0 THEN
                    RAISE EXCEPTION '#1665 WithdrawWatchMailConsentsWhileTheReportIsOff: % account(s) still have such a consent.', after_count;
                END IF;

                RAISE LOG '#1665 WithdrawWatchMailConsentsWhileTheReportIsOff: % account(s) before, % after; ended % followed-company consent(s) and % Branschbevakning consent(s).', before_count, after_count, follow_count, criterion_count;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(WithdrawSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentional no-op, see the class summary.
        }
    }
}
