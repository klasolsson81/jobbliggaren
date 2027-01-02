using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// ADR 0217 (#1665) - each notification mail is a consent of its own, in place of one e-mail consent, a switch for the
    /// report and pauses. The keys live in the <c>job_seekers.preferences</c> jsonb, so the model snapshot moves and no DDL
    /// runs. The data step, <see cref="MapSql"/>, turns a mail on exactly where its whole gate was open before, so nobody
    /// gets a mail they have not chosen and nobody loses one they have.
    ///
    /// <list type="bullet">
    /// <item><b>The Toppmatch mail and the Strong matches</b> were on unless paused. They get keys of their own, with the
    /// e-mail consent's <c>NotificationMailConsentAt</c> as <c>At</c>, copied as the same JSON value. Where the gate was
    /// closed they are off and carry no stamp: a pause was never a withdrawal.</item>
    /// <item><b>The other four</b> keep their keys. One that was on behind a closed gate is ended, with the migration's time
    /// as its <c>WithdrawnAt</c>.</item>
    /// <item><b><c>MailChoicesCarriedOverAt</c></b> is the migration's time on every account where the e-mail consent stood,
    /// also where no mail came on. That consent's three stamps stay as history.</item>
    /// <item><b>Purged:</b> <c>NotificationMailConsentEnabled</c>, <c>PeriodicReportMailOffAt</c>, <c>TopMatchMailOffAt</c>
    /// and <c>MatchSummaryMailOffAt</c>.</item>
    /// </list>
    ///
    /// <para>
    /// Every row is mapped, a soft-deleted one too, and gets the new keys written. A row that has them is left alone, so a
    /// second run changes nothing. It runs under a lock that keeps writers out, and fails as a whole if, for any mail and any
    /// account, the gate after differs from the gate before, or if a mail that is on has no <c>At</c>. The totals go to the
    /// database's own log with <c>RAISE LOG</c>: a <c>NOTICE</c> reaches no log in production.
    /// </para>
    ///
    /// <para>
    /// <b>Down() is an intentional no-op.</b> The purged keys cannot be recovered, and an image from before this migration
    /// knows none of the new ones: it mails nobody and drops them at the next preference write. The way back is a restore from backup, or a roll forward.
    /// </para>
    /// </summary>
    public partial class ReplaceMailConsentWithOneChoicePerMail : Migration
    {
        private const string Mail =
            """
            ((preferences->>'NotificationMailConsentEnabled')::boolean IS TRUE
             AND preferences->>'NotificationMailConsentWithdrawnAt' IS NULL)
            """;

        private const string Watch =
            """
            ((preferences->>'BackgroundMatchNotificationsEnabled')::boolean IS TRUE
             AND preferences->>'NotificationConsentWithdrawnAt' IS NULL)
            """;

        private const string Report = "(preferences->>'PeriodicReportMailOffAt' IS NULL)";

        // What each mail needed before, in the order of MailChoice. Constants so that a counts-only read can quote them.
        internal const string TopMatchBefore = $"({Mail} AND {Watch} AND preferences->>'TopMatchMailOffAt' IS NULL)";
        internal const string StrongBefore =
            $"({Mail} AND {Watch} AND {Report} AND preferences->>'MatchSummaryMailOffAt' IS NULL)";
        internal const string TopInReportBefore = $"({Mail} AND {Watch} AND {Report} AND {TopInReportStands})";
        internal const string GoodBefore = $"({Mail} AND {Watch} AND {Report} AND {GoodStands})";
        internal const string FollowedBefore = $"({Mail} AND {Report} AND {FollowedStands})";
        internal const string CriterionBefore = $"({Mail} AND {Report} AND {CriterionStands})";

        private const string TopInReportStands =
            """
            ((preferences->>'TopMatchReportMailEnabled')::boolean IS TRUE
             AND preferences->>'TopMatchReportMailWithdrawnAt' IS NULL)
            """;

        private const string GoodStands =
            """
            ((preferences->>'GoodMatchReportMailEnabled')::boolean IS TRUE
             AND preferences->>'GoodMatchReportMailWithdrawnAt' IS NULL)
            """;

        private const string FollowedStands =
            """
            ((preferences->>'FollowedCompanyNotificationsEnabled')::boolean IS TRUE
             AND preferences->>'FollowedCompanyNotificationConsentWithdrawnAt' IS NULL)
            """;

        private const string CriterionStands =
            """
            ((preferences->>'CriterionAdMailConsentEnabled')::boolean IS TRUE
             AND preferences->>'CriterionAdMailConsentWithdrawnAt' IS NULL)
            """;

        // SPOT: the exact statement this migration runs, exposed so the Testcontainers suite runs the real SQL and not
        // a twin of it (precedent: PurgeStaleGradeGateMatches.PurgeSql). The stamp is UTC with an explicit +00:00, the
        // shape the owned-JSON writer gives every other stamp in the document.
        internal const string MapSql =
            $$"""
            DO $$
            DECLARE
                stamp constant jsonb := to_jsonb(to_char(now() AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US') || '+00:00');
                mapped_count integer;
                carried_count integer;
                ended_count integer;
                wrong_count integer;
                totals text;
            BEGIN
                LOCK TABLE job_seekers IN SHARE ROW EXCLUSIVE MODE;

                CREATE TEMPORARY TABLE mail_before ON COMMIT DROP AS
                SELECT id,
                       {{Mail}} AS mail,
                       {{TopMatchBefore}} AS top_direct,
                       {{TopInReportBefore}} AS top_report,
                       {{StrongBefore}} AS strong,
                       {{GoodBefore}} AS good,
                       {{FollowedBefore}} AS followed,
                       {{CriterionBefore}} AS criterion,
                       ({{TopInReportStands}})::integer + ({{GoodStands}})::integer
                           + ({{FollowedStands}})::integer + ({{CriterionStands}})::integer AS standing
                FROM job_seekers
                WHERE NOT preferences ? 'TopMatchMailEnabled';

                UPDATE job_seekers AS seeker
                SET preferences = (seeker.preferences
                        - 'NotificationMailConsentEnabled' - 'PeriodicReportMailOffAt'
                        - 'TopMatchMailOffAt' - 'MatchSummaryMailOffAt')
                    || jsonb_build_object(
                        'TopMatchMailEnabled', before.top_direct,
                        'TopMatchMailAt',
                            CASE WHEN before.top_direct THEN seeker.preferences->'NotificationMailConsentAt' END,
                        'TopMatchMailWithdrawnAt', NULL,
                        'StrongMatchReportMailEnabled', before.strong,
                        'StrongMatchReportMailAt',
                            CASE WHEN before.strong THEN seeker.preferences->'NotificationMailConsentAt' END,
                        'StrongMatchReportMailWithdrawnAt', NULL,
                        'NotificationConsentGivenWithMail', false,
                        'MailChoicesCarriedOverAt', CASE WHEN before.mail THEN stamp END)
                    || CASE WHEN {{TopInReportStands}} AND NOT before.top_report THEN jsonb_build_object(
                        'TopMatchReportMailEnabled', false, 'TopMatchReportMailWithdrawnAt', stamp) ELSE '{}' END
                    || CASE WHEN {{GoodStands}} AND NOT before.good THEN jsonb_build_object(
                        'GoodMatchReportMailEnabled', false, 'GoodMatchReportMailWithdrawnAt', stamp) ELSE '{}' END
                    || CASE WHEN {{FollowedStands}} AND NOT before.followed THEN jsonb_build_object(
                        'FollowedCompanyNotificationsEnabled', false,
                        'FollowedCompanyNotificationConsentWithdrawnAt', stamp) ELSE '{}' END
                    || CASE WHEN {{CriterionStands}} AND NOT before.criterion THEN jsonb_build_object(
                        'CriterionAdMailConsentEnabled', false,
                        'CriterionAdMailConsentWithdrawnAt', stamp) ELSE '{}' END
                FROM mail_before AS before
                WHERE before.id = seeker.id;
                GET DIAGNOSTICS mapped_count = ROW_COUNT;

                CREATE TEMPORARY TABLE mail_after ON COMMIT DROP AS
                SELECT seeker.id,
                       {{Watch}} AND (preferences->>'TopMatchMailEnabled')::boolean IS TRUE
                           AND preferences->>'TopMatchMailWithdrawnAt' IS NULL AS top_direct,
                       {{Watch}} AND {{TopInReportStands}} AS top_report,
                       {{Watch}} AND (preferences->>'StrongMatchReportMailEnabled')::boolean IS TRUE
                           AND preferences->>'StrongMatchReportMailWithdrawnAt' IS NULL AS strong,
                       {{Watch}} AND {{GoodStands}} AS good,
                       {{FollowedStands}} AS followed,
                       {{CriterionStands}} AS criterion,
                       ((preferences->>'TopMatchMailEnabled')::boolean IS TRUE AND preferences->>'TopMatchMailAt' IS NULL)
                       OR ({{TopInReportStands}} AND preferences->>'TopMatchReportMailAt' IS NULL)
                       OR ((preferences->>'StrongMatchReportMailEnabled')::boolean IS TRUE
                           AND preferences->>'StrongMatchReportMailAt' IS NULL)
                       OR ({{GoodStands}} AND preferences->>'GoodMatchReportMailAt' IS NULL)
                       OR ({{FollowedStands}} AND preferences->>'FollowedCompanyNotificationConsentAt' IS NULL)
                       OR ({{CriterionStands}} AND preferences->>'CriterionAdMailConsentAt' IS NULL) AS lacks_at,
                       ({{TopInReportStands}})::integer + ({{GoodStands}})::integer
                           + ({{FollowedStands}})::integer + ({{CriterionStands}})::integer AS standing
                FROM job_seekers AS seeker
                JOIN mail_before USING (id);

                SELECT count(*) INTO wrong_count
                FROM mail_before AS before
                LEFT JOIN mail_after AS after USING (id)
                WHERE after.id IS NULL
                   OR after.lacks_at
                   OR (before.top_direct, before.top_report, before.strong, before.good, before.followed, before.criterion)
                      IS DISTINCT FROM
                      (after.top_direct, after.top_report, after.strong, after.good, after.followed, after.criterion);
                IF wrong_count <> 0 THEN
                    RAISE EXCEPTION '#1665 ReplaceMailConsentWithOneChoicePerMail: % account(s) would get or lose a mail, or have one on without its time.', wrong_count;
                END IF;

                SELECT count(*) FILTER (WHERE mail) INTO carried_count FROM mail_before;
                SELECT coalesce(sum(before.standing - after.standing), 0) INTO ended_count
                FROM mail_before AS before JOIN mail_after AS after USING (id);
                SELECT format('top match %s, in the report: top %s, strong %s, good %s, followed companies %s, Branschbevakningar %s',
                              count(*) FILTER (WHERE top_direct), count(*) FILTER (WHERE top_report),
                              count(*) FILTER (WHERE strong), count(*) FILTER (WHERE good),
                              count(*) FILTER (WHERE followed), count(*) FILTER (WHERE criterion))
                INTO totals FROM mail_after;

                RAISE LOG '#1665 ReplaceMailConsentWithOneChoicePerMail: % account(s) mapped, % had the e-mail consent, % choice(s) behind a closed gate ended, 0 differ. On before and after: %.', mapped_count, carried_count, ended_count, totals;

                DROP TABLE mail_before, mail_after;
            END $$;
            """;

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(MapSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Intentional no-op, see the class summary.
        }
    }
}
