using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReAchieve.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class AddDisplayDataCache : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<DateTime>(
            name: "GlobalPercentsFetchedAt",
            table: "Games",
            type: "TEXT",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "SchemaAchievementCount",
            table: "Games",
            type: "INTEGER",
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "GlobalPercentsFetchedAt",
            table: "Games");

        migrationBuilder.DropColumn(
            name: "SchemaAchievementCount",
            table: "Games");
    }
}
