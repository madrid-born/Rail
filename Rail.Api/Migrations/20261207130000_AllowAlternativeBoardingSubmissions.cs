using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Rail.Api.Models;

namespace Rail.Api.Migrations;

[DbContext(typeof(AppDbContext))]
[Migration("20261207130000_AllowAlternativeBoardingSubmissions")]
public sealed class AllowAlternativeBoardingSubmissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE COLLABORATION.BoardingPositions DROP CONSTRAINT UQ_BoardingPositions_Location;
            CREATE INDEX IX_CollaborationBoardingPositions_Location ON COLLABORATION.BoardingPositions
                (StationId, TrainConfigurationId, CarriageNumber, DoorNumber);
            CREATE UNIQUE INDEX UX_UserAcceptance_Main_User ON COLLABORATION.__UserAcceptance__ (MainId, UserId);
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP INDEX UX_UserAcceptance_Main_User ON COLLABORATION.__UserAcceptance__;
            DROP INDEX IX_CollaborationBoardingPositions_Location ON COLLABORATION.BoardingPositions;
            ALTER TABLE COLLABORATION.BoardingPositions ADD CONSTRAINT UQ_BoardingPositions_Location
                UNIQUE (StationId, TrainConfigurationId, CarriageNumber, DoorNumber);
            """);
    }
}
