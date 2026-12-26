using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #1665 — moves the model snapshot only. The three keys of the choice to have Good matches listed in the report, and the
    /// stamp that pauses the whole report, live in the <c>job_seekers.preferences</c> jsonb and need no DDL. A row without
    /// the three keys reads as "off", so nobody is turned on here, and a row without the stamp reads as "on", so nobody's
    /// report stops. No stored match is touched: only what is stored after a user's own "on" may be listed.
    /// </summary>
    public partial class AddGoodMatchReportMail : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
