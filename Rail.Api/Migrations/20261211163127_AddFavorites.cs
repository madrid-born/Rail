using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddFavorites : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Favorites",
                schema: "app",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    UserId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    FavoriteType = table.Column<int>(type: "int", nullable: false),
                    ItemId = table.Column<int>(type: "int", nullable: true),
                    DetailedJson = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    Active = table.Column<bool>(type: "bit", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Favorites", x => x.Id);
                    table.CheckConstraint("CK_Favorites_Item", "([FavoriteType] = 1 AND [ItemId] IS NOT NULL AND [DetailedJson] IS NULL) OR ([FavoriteType] = 2 AND [ItemId] IS NULL AND [DetailedJson] IS NOT NULL)");
                });

            migrationBuilder.CreateIndex(
                name: "IX_Favorites_UserId_FavoriteType",
                schema: "app",
                table: "Favorites",
                columns: new[] { "UserId", "FavoriteType" });

            migrationBuilder.Sql("""
                INSERT INTO [app].[Favorites] ([UserId], [FavoriteType], [ItemId], [Active])
                SELECT TRY_CONVERT(uniqueidentifier, [UserId]), 1, [StationId], 1
                FROM [app].[MetroFavoriteStations]
                WHERE LEN([UserId]) = 36 AND TRY_CONVERT(uniqueidentifier, [UserId]) IS NOT NULL
                ORDER BY [AddedAtUtc], [StationId];
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "Favorites",
                schema: "app");
        }
    }
}
