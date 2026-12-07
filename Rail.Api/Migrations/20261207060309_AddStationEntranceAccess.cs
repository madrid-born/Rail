using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddStationEntranceAccess : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                ALTER TABLE [Metro].[StationEntrances] ADD
                    [Elavator] bit NOT NULL CONSTRAINT [DF_StationEntrances_Elavator] DEFAULT (0),
                    [Stairs] bit NOT NULL CONSTRAINT [DF_StationEntrances_Stairs] DEFAULT (0);
                """);
            migrationBuilder.Sql("""
                EXEC(N'ALTER VIEW [MetroRead].[StationEntrances] AS
                SELECT Id, CONVERT(varchar(11), StationId) AS StationId, Code, Latitude, Longitude,
                    EscalatorUp, EscalatorDown, Elavator, Stairs
                FROM [Metro].[StationEntrances];');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                EXEC(N'ALTER VIEW [MetroRead].[StationEntrances] AS
                SELECT Id, CONVERT(varchar(11), StationId) AS StationId, Code, Latitude, Longitude,
                    EscalatorUp, EscalatorDown
                FROM [Metro].[StationEntrances];');
                """);
            migrationBuilder.Sql("""
                ALTER TABLE [Metro].[StationEntrances] DROP CONSTRAINT
                    [DF_StationEntrances_Elavator], [DF_StationEntrances_Stairs];
                ALTER TABLE [Metro].[StationEntrances] DROP COLUMN [Elavator], [Stairs];
                """);
        }
    }
}
