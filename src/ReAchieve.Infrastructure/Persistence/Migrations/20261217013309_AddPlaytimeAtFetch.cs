using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReAchieve.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddPlaytimeAtFetch : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "GamesSkipped",
            table: "RefreshLogs",
            type: "INTEGER",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<int>(
            name: "PlaytimeAtFetchMinutes",
            table: "Games",
            type: "INTEGER",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "GamesSkipped",
            table: "RefreshLogs");

        migrationBuilder.DropColumn(
            name: "PlaytimeAtFetchMinutes",
            table: "Games");
    }
}
