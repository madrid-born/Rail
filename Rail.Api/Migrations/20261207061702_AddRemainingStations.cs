using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddRemainingStations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                CREATE TABLE [COLLABORATION].[RemainingStations] (
                    [Id] int IDENTITY(1, 1) NOT NULL,
                    [StationId] int NOT NULL,
                    CONSTRAINT [PK_RemainingStations] PRIMARY KEY CLUSTERED ([Id]),
                    CONSTRAINT [UQ_RemainingStations_StationId] UNIQUE NONCLUSTERED ([StationId])
                );

                INSERT INTO [COLLABORATION].[RemainingStations] ([StationId])
                SELECT [Id] FROM [Metro].[Stations];
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP TABLE [COLLABORATION].[RemainingStations];");
        }
    }
}
