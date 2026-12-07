using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddBoardingPositionDestinationAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE [Metro].[BoardingPositionDestinations] ADD
                    [Elavator] bit NOT NULL CONSTRAINT [DF_BoardingPositionDestinations_Elavator] DEFAULT (0),
                    [Stairs] bit NOT NULL CONSTRAINT [DF_BoardingPositionDestinations_Stairs] DEFAULT (0);
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE [Metro].[BoardingPositionDestinations] DROP CONSTRAINT
                    [DF_BoardingPositionDestinations_Elavator], [DF_BoardingPositionDestinations_Stairs];
                ALTER TABLE [Metro].[BoardingPositionDestinations] DROP COLUMN [Elavator], [Stairs];
                """);
        }
    }
}
