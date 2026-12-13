using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFavoriteTitleAndCreationDate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DateOfCreation",
                schema: "app",
                table: "Favorites",
                type: "datetimeoffset",
                nullable: true,
                defaultValueSql: "SYSUTCDATETIME()");

            migrationBuilder.AddColumn<string>(
                name: "Title",
                schema: "app",
                table: "Favorites",
                type: "nvarchar(120)",
                maxLength: 120,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DateOfCreation",
                schema: "app",
                table: "Favorites");

            migrationBuilder.DropColumn(
                name: "Title",
                schema: "app",
                table: "Favorites");
        }
    }
}
