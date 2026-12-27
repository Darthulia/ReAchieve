using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReAchieve.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "Profiles",
            columns: table => new
            {
                ProfileId = table.Column<string>(type: "TEXT", maxLength: 17, nullable: false),
                PersonaName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: true),
                AvatarUrl = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                AddedAt = table.Column<DateTime>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Profiles", x => x.ProfileId);
            });

        migrationBuilder.CreateTable(
            name: "Games",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                ProfileId = table.Column<string>(type: "TEXT", maxLength: 17, nullable: false),
                AppId = table.Column<int>(type: "INTEGER", nullable: false),
                Name = table.Column<string>(type: "TEXT", maxLength: 512, nullable: false),
                PlaytimeMinutes = table.Column<int>(type: "INTEGER", nullable: false),
                LastPlayedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                HasAchievements = table.Column<bool>(type: "INTEGER", nullable: true),
                TotalAchievements = table.Column<int>(type: "INTEGER", nullable: false),
                UnlockedAchievements = table.Column<int>(type: "INTEGER", nullable: false),
                LostCompletionSince = table.Column<DateTime>(type: "TEXT", nullable: true),
                LastCheckedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Games", x => x.Id);
                table.UniqueConstraint("AK_Games_ProfileId_AppId", x => new { x.ProfileId, x.AppId });
                table.ForeignKey(
                    name: "FK_Games_Profiles_ProfileId",
                    column: x => x.ProfileId,
                    principalTable: "Profiles",
                    principalColumn: "ProfileId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "Notifications",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                ProfileId = table.Column<string>(type: "TEXT", maxLength: 17, nullable: false),
                Type = table.Column<string>(type: "TEXT", maxLength: 64, nullable: false),
                Title = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Text = table.Column<string>(type: "TEXT", nullable: false),
                CreatedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                AppId = table.Column<int>(type: "INTEGER", nullable: true),
                IsRead = table.Column<bool>(type: "INTEGER", nullable: false),
                ManualAcknowledge = table.Column<bool>(type: "INTEGER", nullable: false),
                AcknowledgedAt = table.Column<DateTime>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_Notifications", x => x.Id);
                table.ForeignKey(
                    name: "FK_Notifications_Profiles_ProfileId",
                    column: x => x.ProfileId,
                    principalTable: "Profiles",
                    principalColumn: "ProfileId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "RefreshLogs",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                ProfileId = table.Column<string>(type: "TEXT", maxLength: 17, nullable: false),
                Mode = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                Outcome = table.Column<string>(type: "TEXT", maxLength: 32, nullable: false),
                StartedAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                FinishedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                GamesChecked = table.Column<int>(type: "INTEGER", nullable: false),
                GamesChanged = table.Column<int>(type: "INTEGER", nullable: false),
                GamesFailed = table.Column<int>(type: "INTEGER", nullable: false),
                Events = table.Column<int>(type: "INTEGER", nullable: false),
                FailedGames = table.Column<string>(type: "TEXT", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_RefreshLogs", x => x.Id);
                table.ForeignKey(
                    name: "FK_RefreshLogs_Profiles_ProfileId",
                    column: x => x.ProfileId,
                    principalTable: "Profiles",
                    principalColumn: "ProfileId",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "GameAchievements",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                ProfileId = table.Column<string>(type: "TEXT", maxLength: 17, nullable: false),
                AppId = table.Column<int>(type: "INTEGER", nullable: false),
                ApiName = table.Column<string>(type: "TEXT", maxLength: 256, nullable: false),
                Unlocked = table.Column<bool>(type: "INTEGER", nullable: false),
                UnlockedAt = table.Column<DateTime>(type: "TEXT", nullable: true),
                DisplayName = table.Column<string>(type: "TEXT", maxLength: 512, nullable: true),
                Description = table.Column<string>(type: "TEXT", nullable: true),
                Hidden = table.Column<bool>(type: "INTEGER", nullable: false),
                IconUrl = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                IconGrayUrl = table.Column<string>(type: "TEXT", maxLength: 1024, nullable: true),
                GlobalPercent = table.Column<double>(type: "REAL", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameAchievements", x => x.Id);
                table.ForeignKey(
                    name: "FK_GameAchievements_Games_ProfileId_AppId",
                    columns: x => new { x.ProfileId, x.AppId },
                    principalTable: "Games",
                    principalColumns: new[] { "ProfileId", "AppId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "GameSnapshots",
            columns: table => new
            {
                Id = table.Column<long>(type: "INTEGER", nullable: false)
                    .Annotation("Sqlite:Autoincrement", true),
                ProfileId = table.Column<string>(type: "TEXT", maxLength: 17, nullable: false),
                AppId = table.Column<int>(type: "INTEGER", nullable: false),
                TakenAt = table.Column<DateTime>(type: "TEXT", nullable: false),
                Total = table.Column<int>(type: "INTEGER", nullable: false),
                Unlocked = table.Column<int>(type: "INTEGER", nullable: false),
                Completed = table.Column<bool>(type: "INTEGER", nullable: false),
                ApiNames = table.Column<string>(type: "TEXT", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_GameSnapshots", x => x.Id);
                table.ForeignKey(
                    name: "FK_GameSnapshots_Games_ProfileId_AppId",
                    columns: x => new { x.ProfileId, x.AppId },
                    principalTable: "Games",
                    principalColumns: new[] { "ProfileId", "AppId" },
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_GameAchievements_ProfileId_AppId_ApiName",
            table: "GameAchievements",
            columns: new[] { "ProfileId", "AppId", "ApiName" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_GameSnapshots_ProfileId_AppId_TakenAt",
            table: "GameSnapshots",
            columns: new[] { "ProfileId", "AppId", "TakenAt" });

        migrationBuilder.CreateIndex(
            name: "IX_Notifications_ProfileId_CreatedAt",
            table: "Notifications",
            columns: new[] { "ProfileId", "CreatedAt" });

        migrationBuilder.CreateIndex(
            name: "IX_RefreshLogs_ProfileId_StartedAt",
            table: "RefreshLogs",
            columns: new[] { "ProfileId", "StartedAt" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "GameAchievements");

        migrationBuilder.DropTable(
            name: "GameSnapshots");

        migrationBuilder.DropTable(
            name: "Notifications");

        migrationBuilder.DropTable(
            name: "RefreshLogs");

        migrationBuilder.DropTable(
            name: "Games");

        migrationBuilder.DropTable(
            name: "Profiles");
    }
}
