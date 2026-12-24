using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RhaGo.Api.Migrations;

/// <inheritdoc />
public partial class _20261224022728_AddIsFeaturedToProducts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "IsFeatured",
            table: "Products",
            type: "bit",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "IsFeatured",
            table: "Products");
    }
}
