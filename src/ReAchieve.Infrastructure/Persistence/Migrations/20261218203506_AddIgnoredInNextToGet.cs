using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ReAchieve.Infrastructure.Persistence.Migrations;
/// <inheritdoc />
public partial class AddIgnoredInNextToGet : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IgnoredInNextToGet",
            table: "Games",
            type: "INTEGER",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IgnoredInNextToGet",
            table: "Games");
    }
}
