using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DashboardApi.Migrations
{
    /// <inheritdoc />
    public partial class v6_redmine_widget_prefs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "HoursDefaultShowParents",
                table: "RedmineSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<string>(
                name: "HoursDefaultZones",
                table: "RedmineSettings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<bool>(
                name: "HoursOverrunByMeOnly",
                table: "RedmineSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "TasksDefaultGreenOpen",
                table: "RedmineSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "TasksDefaultShowParents",
                table: "RedmineSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "TasksDefaultYellowOpen",
                table: "RedmineSettings",
                type: "INTEGER",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "HoursDefaultShowParents",
                table: "RedmineSettings");

            migrationBuilder.DropColumn(
                name: "HoursDefaultZones",
                table: "RedmineSettings");

            migrationBuilder.DropColumn(
                name: "HoursOverrunByMeOnly",
                table: "RedmineSettings");

            migrationBuilder.DropColumn(
                name: "TasksDefaultGreenOpen",
                table: "RedmineSettings");

            migrationBuilder.DropColumn(
                name: "TasksDefaultShowParents",
                table: "RedmineSettings");

            migrationBuilder.DropColumn(
                name: "TasksDefaultYellowOpen",
                table: "RedmineSettings");
        }
    }
}
