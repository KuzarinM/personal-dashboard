using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DashboardApi.Migrations
{
    /// <inheritdoc />
    public partial class v5_redmine_integration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "RedmineIssueId",
                table: "Tasks",
                type: "INTEGER",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "RedmineActiveSessions",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    UserId = table.Column<int>(type: "INTEGER", nullable: false),
                    RedmineIssueId = table.Column<int>(type: "INTEGER", nullable: true),
                    IssueSubject = table.Column<string>(type: "TEXT", nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    TimezoneOffsetMin = table.Column<int>(type: "INTEGER", nullable: false),
                    PausedByBreakIssueId = table.Column<int>(type: "INTEGER", nullable: true),
                    PausedByBreakSubject = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RedmineActiveSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RedmineActiveSessions_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_RedmineActiveSessions_Users_UserId",
                        column: x => x.UserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RedmineIssues",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    RedmineIssueId = table.Column<int>(type: "INTEGER", nullable: false),
                    Subject = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectId = table.Column<int>(type: "INTEGER", nullable: false),
                    ProjectName = table.Column<string>(type: "TEXT", nullable: false),
                    StatusId = table.Column<int>(type: "INTEGER", nullable: false),
                    StatusName = table.Column<string>(type: "TEXT", nullable: false),
                    Zone = table.Column<string>(type: "TEXT", nullable: false),
                    AssignedToId = table.Column<int>(type: "INTEGER", nullable: true),
                    AssignedToName = table.Column<string>(type: "TEXT", nullable: true),
                    ParentIssueId = table.Column<int>(type: "INTEGER", nullable: true),
                    HasChildren = table.Column<bool>(type: "INTEGER", nullable: false),
                    EstimatedHours = table.Column<double>(type: "REAL", nullable: true),
                    SpentHoursTotal = table.Column<double>(type: "REAL", nullable: false),
                    SpentHoursMe = table.Column<double>(type: "REAL", nullable: false),
                    UpdatedOnUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    ZoneChangedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    HasUnreadZoneChange = table.Column<bool>(type: "INTEGER", nullable: false),
                    FirstSeenAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    LastSyncedAtUtc = table.Column<DateTime>(type: "TEXT", nullable: false),
                    MatchedSourceIdsJson = table.Column<string>(type: "TEXT", nullable: false),
                    IsInActiveSource = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RedmineIssues", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RedmineIssues_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RedmineSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    BaseUrl = table.Column<string>(type: "TEXT", nullable: false),
                    ApiToken = table.Column<string>(type: "TEXT", nullable: false),
                    PollIntervalSec = table.Column<int>(type: "INTEGER", nullable: false),
                    YellowStaleHours = table.Column<int>(type: "INTEGER", nullable: false),
                    TimezoneOffsetMin = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrentRedmineUserId = table.Column<int>(type: "INTEGER", nullable: true),
                    CurrentRedmineUsername = table.Column<string>(type: "TEXT", nullable: true),
                    LastDictionarySyncUtc = table.Column<DateTime>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RedmineSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RedmineSettings_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RedmineProjectCaches",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    RedmineSettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    RedmineProjectId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Identifier = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RedmineProjectCaches", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RedmineProjectCaches_RedmineSettings_RedmineSettingsId",
                        column: x => x.RedmineSettingsId,
                        principalTable: "RedmineSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RedmineSources",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    RedmineSettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    QueryParams = table.Column<string>(type: "TEXT", nullable: false),
                    ProjectIdentifier = table.Column<string>(type: "TEXT", nullable: true),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    LastMaxUpdatedOnUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastFullReconcileUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastSyncAtUtc = table.Column<DateTime>(type: "TEXT", nullable: true),
                    LastError = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RedmineSources", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RedmineSources_RedmineSettings_RedmineSettingsId",
                        column: x => x.RedmineSettingsId,
                        principalTable: "RedmineSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "RedmineStatusMaps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    RedmineSettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    RedmineStatusId = table.Column<int>(type: "INTEGER", nullable: false),
                    StatusName = table.Column<string>(type: "TEXT", nullable: false),
                    IsClosed = table.Column<bool>(type: "INTEGER", nullable: false),
                    Zone = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RedmineStatusMaps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RedmineStatusMaps_RedmineSettings_RedmineSettingsId",
                        column: x => x.RedmineSettingsId,
                        principalTable: "RedmineSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RedmineActiveSessions_DashboardId_UserId",
                table: "RedmineActiveSessions",
                columns: new[] { "DashboardId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RedmineActiveSessions_UserId",
                table: "RedmineActiveSessions",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_RedmineIssues_DashboardId_RedmineIssueId",
                table: "RedmineIssues",
                columns: new[] { "DashboardId", "RedmineIssueId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RedmineProjectCaches_RedmineSettingsId_RedmineProjectId",
                table: "RedmineProjectCaches",
                columns: new[] { "RedmineSettingsId", "RedmineProjectId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RedmineSettings_DashboardId",
                table: "RedmineSettings",
                column: "DashboardId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_RedmineSources_RedmineSettingsId",
                table: "RedmineSources",
                column: "RedmineSettingsId");

            migrationBuilder.CreateIndex(
                name: "IX_RedmineStatusMaps_RedmineSettingsId_RedmineStatusId",
                table: "RedmineStatusMaps",
                columns: new[] { "RedmineSettingsId", "RedmineStatusId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "RedmineActiveSessions");

            migrationBuilder.DropTable(
                name: "RedmineIssues");

            migrationBuilder.DropTable(
                name: "RedmineProjectCaches");

            migrationBuilder.DropTable(
                name: "RedmineSources");

            migrationBuilder.DropTable(
                name: "RedmineStatusMaps");

            migrationBuilder.DropTable(
                name: "RedmineSettings");

            migrationBuilder.DropColumn(
                name: "RedmineIssueId",
                table: "Tasks");
        }
    }
}
