using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #1665 — the mail state of a Branschbevakning hit, and the snapshot's keys for the Branschbevakning mail consent, which
    /// live in the <c>job_seekers.preferences</c> jsonb and need no DDL.
    ///
    /// <para>
    /// <b>The default is <c>'Withheld'</c>, never mailed, and it stays in the database.</b> It is what every row written
    /// before this migration gets, and what an older image's insert gets after a rollback. The current code always sends
    /// the state itself.
    /// </para>
    /// </summary>
    public partial class AddCriterionAdMailStateAndConsent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "notification_status",
                table: "company_watch_criterion_ad_hits",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "Withheld");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "sent_at",
                table: "company_watch_criterion_ad_hits",
                type: "timestamp with time zone",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "notification_status",
                table: "company_watch_criterion_ad_hits");

            migrationBuilder.DropColumn(
                name: "sent_at",
                table: "company_watch_criterion_ad_hits");
        }
    }
}
