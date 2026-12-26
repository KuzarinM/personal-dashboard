using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DashboardApi.Migrations
{
    /// <inheritdoc />
    public partial class v4_normalize_integrations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_DndCharacters_DashboardId",
                table: "DndCharacters");

            migrationBuilder.DropIndex(
                name: "IX_DndCatalogs_UserId",
                table: "DndCatalogs");

            migrationBuilder.DropIndex(
                name: "IX_DashboardAccesses_DashboardId",
                table: "DashboardAccesses");

            migrationBuilder.CreateTable(
                name: "CryptoWatchlistItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    CoinId = table.Column<string>(type: "TEXT", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CryptoWatchlistItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CryptoWatchlistItems_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "EmailSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    Protocol = table.Column<string>(type: "TEXT", nullable: false),
                    Host = table.Column<string>(type: "TEXT", nullable: false),
                    Port = table.Column<int>(type: "INTEGER", nullable: false),
                    SecurityMode = table.Column<string>(type: "TEXT", nullable: false),
                    AllowSelfSigned = table.Column<bool>(type: "INTEGER", nullable: false),
                    Username = table.Column<string>(type: "TEXT", nullable: false),
                    Password = table.Column<string>(type: "TEXT", nullable: false),
                    Mailbox = table.Column<string>(type: "TEXT", nullable: false),
                    FetchLimit = table.Column<int>(type: "INTEGER", nullable: false),
                    Pop3SeenRetentionDays = table.Column<int>(type: "INTEGER", nullable: false),
                    ExcludeSenderRegex = table.Column<string>(type: "TEXT", nullable: true),
                    ExcludeSubjectRegex = table.Column<string>(type: "TEXT", nullable: true),
                    LinkTemplate = table.Column<string>(type: "TEXT", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmailSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmailSettings_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FiatSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    BaseCurrency = table.Column<string>(type: "TEXT", nullable: false),
                    UseInverse = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FiatSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FiatSettings_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TelegramSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    Session = table.Column<string>(type: "TEXT", nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TelegramSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TelegramSettings_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "UserStatusWatchlistItems",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    WatchedUserId = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_UserStatusWatchlistItems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_UserStatusWatchlistItems_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_UserStatusWatchlistItems_Users_WatchedUserId",
                        column: x => x.WatchedUserId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WeatherSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    Latitude = table.Column<double>(type: "REAL", nullable: false),
                    Longitude = table.Column<double>(type: "REAL", nullable: false),
                    CityName = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WeatherSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WeatherSettings_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebScraperSettings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    DashboardId = table.Column<int>(type: "INTEGER", nullable: false),
                    InterestsPrompt = table.Column<string>(type: "TEXT", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebScraperSettings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebScraperSettings_Dashboards_DashboardId",
                        column: x => x.DashboardId,
                        principalTable: "Dashboards",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "FiatTargetCurrencies",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    FiatSettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    CurrencyCode = table.Column<string>(type: "TEXT", nullable: false),
                    SortOrder = table.Column<int>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FiatTargetCurrencies", x => x.Id);
                    table.ForeignKey(
                        name: "FK_FiatTargetCurrencies_FiatSettings_FiatSettingsId",
                        column: x => x.FiatSettingsId,
                        principalTable: "FiatSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TelegramChatAliases",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    TelegramSettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    OriginalName = table.Column<string>(type: "TEXT", nullable: false),
                    AliasName = table.Column<string>(type: "TEXT", nullable: false),
                    HideText = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TelegramChatAliases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_TelegramChatAliases_TelegramSettings_TelegramSettingsId",
                        column: x => x.TelegramSettingsId,
                        principalTable: "TelegramSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "WebScraperTargets",
                columns: table => new
                {
                    Id = table.Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    WebScraperSettingsId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Url = table.Column<string>(type: "TEXT", nullable: false),
                    TargetType = table.Column<string>(type: "TEXT", nullable: false),
                    IsEnabled = table.Column<bool>(type: "INTEGER", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_WebScraperTargets", x => x.Id);
                    table.ForeignKey(
                        name: "FK_WebScraperTargets_WebScraperSettings_WebScraperSettingsId",
                        column: x => x.WebScraperSettingsId,
                        principalTable: "WebScraperSettings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_Users_Username",
                table: "Users",
                column: "Username",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DndCharacters_DashboardId",
                table: "DndCharacters",
                column: "DashboardId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DndCatalogs_UserId",
                table: "DndCatalogs",
                column: "UserId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_DashboardAccesses_DashboardId_UserId",
                table: "DashboardAccesses",
                columns: new[] { "DashboardId", "UserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CryptoWatchlistItems_DashboardId_CoinId",
                table: "CryptoWatchlistItems",
                columns: new[] { "DashboardId", "CoinId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_EmailSettings_DashboardId",
                table: "EmailSettings",
                column: "DashboardId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FiatSettings_DashboardId",
                table: "FiatSettings",
                column: "DashboardId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_FiatTargetCurrencies_FiatSettingsId_CurrencyCode",
                table: "FiatTargetCurrencies",
                columns: new[] { "FiatSettingsId", "CurrencyCode" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TelegramChatAliases_TelegramSettingsId_OriginalName",
                table: "TelegramChatAliases",
                columns: new[] { "TelegramSettingsId", "OriginalName" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TelegramSettings_DashboardId",
                table: "TelegramSettings",
                column: "DashboardId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserStatusWatchlistItems_DashboardId_WatchedUserId",
                table: "UserStatusWatchlistItems",
                columns: new[] { "DashboardId", "WatchedUserId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_UserStatusWatchlistItems_WatchedUserId",
                table: "UserStatusWatchlistItems",
                column: "WatchedUserId");

            migrationBuilder.CreateIndex(
                name: "IX_WeatherSettings_DashboardId",
                table: "WeatherSettings",
                column: "DashboardId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebScraperSettings_DashboardId",
                table: "WebScraperSettings",
                column: "DashboardId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_WebScraperTargets_WebScraperSettingsId",
                table: "WebScraperTargets",
                column: "WebScraperSettingsId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CryptoWatchlistItems");

            migrationBuilder.DropTable(
                name: "EmailSettings");

            migrationBuilder.DropTable(
                name: "FiatTargetCurrencies");

            migrationBuilder.DropTable(
                name: "TelegramChatAliases");

            migrationBuilder.DropTable(
                name: "UserStatusWatchlistItems");

            migrationBuilder.DropTable(
                name: "WeatherSettings");

            migrationBuilder.DropTable(
                name: "WebScraperTargets");

            migrationBuilder.DropTable(
                name: "FiatSettings");

            migrationBuilder.DropTable(
                name: "TelegramSettings");

            migrationBuilder.DropTable(
                name: "WebScraperSettings");

            migrationBuilder.DropIndex(
                name: "IX_Users_Username",
                table: "Users");

            migrationBuilder.DropIndex(
                name: "IX_DndCharacters_DashboardId",
                table: "DndCharacters");

            migrationBuilder.DropIndex(
                name: "IX_DndCatalogs_UserId",
                table: "DndCatalogs");

            migrationBuilder.DropIndex(
                name: "IX_DashboardAccesses_DashboardId_UserId",
                table: "DashboardAccesses");

            migrationBuilder.CreateIndex(
                name: "IX_DndCharacters_DashboardId",
                table: "DndCharacters",
                column: "DashboardId");

            migrationBuilder.CreateIndex(
                name: "IX_DndCatalogs_UserId",
                table: "DndCatalogs",
                column: "UserId");

            migrationBuilder.CreateIndex(
                name: "IX_DashboardAccesses_DashboardId",
                table: "DashboardAccesses",
                column: "DashboardId");
        }
    }
}
