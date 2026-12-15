using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Jobbliggaren.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// #2402 — the bell's switch for the whole bell, <c>NotificationFeedOffAt</c>, and its grade floor,
    /// <c>NotificationFeedNonTopMatchesOffAt</c>, live in the <c>job_seekers.preferences</c> jsonb, so this migration
    /// moves only the model snapshot and carries no DDL (the form of <c>AddNotificationFeedCriterionAdsSwitch</c>). A row
    /// written before it has neither key, which reads as on: the whole bell shows, and Good and Strong matches reach it.
    /// </summary>
    public partial class AddNotificationFeedMasterAndFloorSwitches : Migration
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
