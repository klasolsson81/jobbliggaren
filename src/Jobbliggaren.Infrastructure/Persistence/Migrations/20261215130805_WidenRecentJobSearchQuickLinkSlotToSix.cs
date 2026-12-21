using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #2424 (ADR 0188, Amendment 2026-12-15) — six quick links in the /jobb hero instead of three (Klas, 2026-12-15:
    /// "Ja, höj till 6"). The CHECK on <c>recent_job_searches.quick_link_slot</c> admits 1 to 6
    /// (<c>QuickLinkCap.MaxTotal</c>); the column and the partial unique index per job seeker are unchanged, so the store
    /// still bounds the marked searches on its own.
    ///
    /// <para>
    /// <b>No data step.</b> Every stored slot is 1 to 3, inside the wider range.
    /// </para>
    ///
    /// <para>
    /// <b>Locks.</b> Dropping and adding a CHECK take ACCESS EXCLUSIVE, and the add scans the table to validate it; every
    /// committed search writes this table, so <c>SET LOCAL lock_timeout</c> turns a queue behind a long transaction into
    /// a loud deploy failure that the next reconcile retries (the form of <c>AddRecentJobSearchQuickLinkSlot</c>).
    /// </para>
    ///
    /// <para>
    /// <b>Down is destructive</b> by this repository's convention: a search holding slot 4, 5 or 6 stops being a quick
    /// link, so the narrower CHECK can be added again; the search itself stays.
    /// </para>
    /// </summary>
    public partial class WidenRecentJobSearchQuickLinkSlotToSix : Migration
    {
        private const string BoundTheLockWait = "SET LOCAL lock_timeout = '3s';";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(BoundTheLockWait);

            migrationBuilder.DropCheckConstraint(
                name: "ck_recent_job_searches_quick_link_slot",
                table: "recent_job_searches");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recent_job_searches_quick_link_slot",
                table: "recent_job_searches",
                sql: "\"quick_link_slot\" BETWEEN 1 AND 6");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(BoundTheLockWait);

            migrationBuilder.Sql("UPDATE recent_job_searches SET quick_link_slot = NULL WHERE quick_link_slot > 3;");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recent_job_searches_quick_link_slot",
                table: "recent_job_searches");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recent_job_searches_quick_link_slot",
                table: "recent_job_searches",
                sql: "\"quick_link_slot\" BETWEEN 1 AND 3");
        }
    }
}
