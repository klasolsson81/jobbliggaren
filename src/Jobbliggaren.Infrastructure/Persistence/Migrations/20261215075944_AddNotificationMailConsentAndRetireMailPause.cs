using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #2413 - the e-mail consent's four keys (<c>NotificationMailConsentEnabled</c>, <c>NotificationMailConsentAt</c>,
    /// <c>NotificationMailConsentWithdrawnAt</c>, <c>NotificationMailConsentCarriedOverAt</c>) live in the
    /// <c>job_seekers.preferences</c> jsonb and the retired <c>NotificationMailOffAt</c> leaves it, so the model snapshot
    /// moves and no DDL runs (the form of <c>AddNotificationFeedMasterAndFloorSwitches</c>). What this migration adds is
    /// one data step, <see cref="MapSql"/>, which runs in the migration's own transaction in this order:
    ///
    /// <list type="number">
    /// <item><b>Carry.</b> An account whose background-match consent holds and whose master pause was off gets the e-mail
    /// consent, so that it is mailed before and after. <c>NotificationMailConsentAt</c> is the account's own
    /// <c>NotificationConsentAt</c>, copied as the same JSON value and never null; <c>NotificationMailConsentCarriedOverAt</c>
    /// says the row itself that the consent is derived. No withdrawal is stamped anywhere, and every other key stays as it
    /// was. The predicate is <see cref="CarryPredicate"/>, its own constant so that a counts-only read can quote it.</item>
    /// <item><b>Hold back.</b> A row whose master pause is set gets <c>NotificationMailConsentEnabled</c> written as
    /// <c>false</c>, which reads exactly like the missing key. It is there for step 3 and for a re-run: the pause is the one
    /// thing <see cref="CarryPredicate"/> reads that the purge erases, so without this key a second run would find the row
    /// looking like one that never had a pause, and carry it.</item>
    /// <item><b>Purge.</b> <c>NotificationMailOffAt</c> is removed from every row that has the key, soft-deleted rows
    /// included. It runs after the other two because they read it. Rows written since
    /// <c>AddNotificationMailPauses</c> carry the key as a JSON <c>null</c> when nothing was paused, so the purged count is
    /// the number of rows that carried the key, not the number that were paused.</item>
    /// </list>
    ///
    /// <para>
    /// A JSON <c>null</c> and a missing key read alike under <c>-&gt;&gt;</c> (both give SQL NULL), which is what lets one
    /// predicate cover every writer back to <c>AddNotificationMailPauses</c>. <c>?</c> alone tells the two apart.
    /// </para>
    ///
    /// <para>
    /// <b>Down() is an intentional no-op.</b> A purged pause stamp cannot be recovered, and an image from before this
    /// migration reads none of the four keys, so it would mail every account whose master pause was erased. The way back
    /// across this migration is a restore from backup, or a roll forward, never an older image against this data.
    /// </para>
    /// </summary>
    public partial class AddNotificationMailConsentAndRetireMailPause : Migration
    {
        /// <summary>
        /// The rows that are carried: the account exists, its background-match consent holds, its master pause is off, the
        /// consent has a stamp to copy, and the e-mail consent has not been written yet. The last conjunct is what keeps a
        /// withdrawal made after the carry from being granted again.
        /// </summary>
        internal const string CarryPredicate =
            """
            deleted_at IS NULL
            AND (preferences->>'BackgroundMatchNotificationsEnabled')::boolean IS TRUE
            AND preferences->>'NotificationConsentWithdrawnAt' IS NULL
            AND preferences->>'NotificationMailOffAt' IS NULL
            AND preferences->>'NotificationConsentAt' IS NOT NULL
            AND NOT preferences ? 'NotificationMailConsentEnabled'
            """;

        // SPOT: the exact statement this migration runs, exposed so the Testcontainers suite runs the real SQL and not
        // a twin of it (precedent: PurgeStaleGradeGateMatches.PurgeSql). The stamp is written as UTC with an explicit
        // +00:00, the shape the owned-JSON writer gives every other stamp in the document, which its reader parses back
        // to a DateTimeOffset; a timestamp without an offset would be read as local time.
        internal const string MapSql =
            $$"""
            DO $$
            DECLARE
                carried_count integer;
                held_back_count integer;
                purged_count integer;
            BEGIN
                UPDATE job_seekers
                SET preferences = preferences || jsonb_build_object(
                    'NotificationMailConsentEnabled', true,
                    'NotificationMailConsentAt', preferences->'NotificationConsentAt',
                    'NotificationMailConsentCarriedOverAt',
                    to_jsonb(to_char(now() AT TIME ZONE 'UTC', 'YYYY-MM-DD"T"HH24:MI:SS.US') || '+00:00'))
                WHERE {{CarryPredicate}};
                GET DIAGNOSTICS carried_count = ROW_COUNT;

                UPDATE job_seekers
                SET preferences = preferences || jsonb_build_object('NotificationMailConsentEnabled', false)
                WHERE preferences->>'NotificationMailOffAt' IS NOT NULL
                  AND NOT preferences ? 'NotificationMailConsentEnabled';
                GET DIAGNOSTICS held_back_count = ROW_COUNT;

                UPDATE job_seekers
                SET preferences = preferences - 'NotificationMailOffAt'
                WHERE preferences ? 'NotificationMailOffAt';
                GET DIAGNOSTICS purged_count = ROW_COUNT;

                RAISE NOTICE '#2413 e-mail consent (AddNotificationMailConsentAndRetireMailPause): carried the consent to % account(s), held back % paused account(s), purged the retired NotificationMailOffAt key from % row(s).', carried_count, held_back_count, purged_count;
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
            // Intentional no-op (precedent: PurgeStaleGradeGateMatches). The model snapshot is the only structural change
            // and it carries no DDL; the data step is one-way, see the class summary.
        }
    }
}
