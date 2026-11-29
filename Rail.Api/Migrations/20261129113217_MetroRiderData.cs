using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class MetroRiderData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_FavoriteStations_AspNetUsers_UserId",
                schema: "Metro",
                table: "FavoriteStations");

            migrationBuilder.DropForeignKey(
                name: "FK_FavoriteStations_Stations_StationId",
                schema: "Metro",
                table: "FavoriteStations");

            migrationBuilder.DropForeignKey(
                name: "FK_ServiceAlertLines_Lines_LineId",
                schema: "Metro",
                table: "ServiceAlertLines");

            migrationBuilder.DropForeignKey(
                name: "FK_ServiceAlertLines_ServiceAlerts_AlertId",
                schema: "Metro",
                table: "ServiceAlertLines");

            migrationBuilder.DropForeignKey(
                name: "FK_ServiceAlertStations_ServiceAlerts_AlertId",
                schema: "Metro",
                table: "ServiceAlertStations");

            migrationBuilder.DropForeignKey(
                name: "FK_ServiceAlertStations_Stations_StationId",
                schema: "Metro",
                table: "ServiceAlertStations");

            migrationBuilder.DropForeignKey(
                name: "FK_StationAmenities_Stations_StationId",
                schema: "Metro",
                table: "StationAmenities");

            migrationBuilder.DropTable(
                name: "HolidayEvents",
                schema: "Metro");

            migrationBuilder.DropIndex(
                name: "IX_TrackSegments_FromStationId_Status",
                schema: "Metro",
                table: "TrackSegments");

            migrationBuilder.DropIndex(
                name: "IX_TrackSegments_ToStationId_Status",
                schema: "Metro",
                table: "TrackSegments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_TrackSegments_Status",
                schema: "Metro",
                table: "TrackSegments");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Stations_Status",
                schema: "Metro",
                table: "Stations");

            migrationBuilder.DropPrimaryKey(
                name: "PK_StationAmenities",
                schema: "Metro",
                table: "StationAmenities");

            migrationBuilder.DropCheckConstraint(
                name: "CK_StationAmenities_Type",
                schema: "Metro",
                table: "StationAmenities");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RouteStops_Status",
                schema: "Metro",
                table: "RouteStops");

            migrationBuilder.DropCheckConstraint(
                name: "CK_Lines_Status",
                schema: "Metro",
                table: "Lines");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ServiceAlertStations",
                schema: "Metro",
                table: "ServiceAlertStations");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ServiceAlerts",
                schema: "Metro",
                table: "ServiceAlerts");

            migrationBuilder.DropPrimaryKey(
                name: "PK_ServiceAlertLines",
                schema: "Metro",
                table: "ServiceAlertLines");

            migrationBuilder.DropPrimaryKey(
                name: "PK_FavoriteStations",
                schema: "Metro",
                table: "FavoriteStations");

            migrationBuilder.DropColumn(
                name: "Confidence",
                schema: "Metro",
                table: "TransferRules");

            migrationBuilder.DropColumn(
                name: "AddressEn",
                schema: "Metro",
                table: "StationEntrances");

            migrationBuilder.DropColumn(
                name: "AddressFa",
                schema: "Metro",
                table: "StationEntrances");

            migrationBuilder.DropColumn(
                name: "NameEn",
                schema: "Metro",
                table: "StationEntrances");

            migrationBuilder.DropColumn(
                name: "NameFa",
                schema: "Metro",
                table: "StationEntrances");

            migrationBuilder.RenameTable(
                name: "ServiceAlertStations",
                schema: "Metro",
                newName: "MetroServiceAlertStations",
                newSchema: "app");

            migrationBuilder.RenameTable(
                name: "ServiceAlerts",
                schema: "Metro",
                newName: "MetroServiceAlerts",
                newSchema: "app");

            migrationBuilder.RenameTable(
                name: "ServiceAlertLines",
                schema: "Metro",
                newName: "MetroServiceAlertLines",
                newSchema: "app");

            migrationBuilder.RenameTable(
                name: "FavoriteStations",
                schema: "Metro",
                newName: "MetroFavoriteStations",
                newSchema: "app");

            migrationBuilder.DropColumn("IsStepFree", "StationEntrances", "Metro");
            migrationBuilder.AddColumn<bool>("EscalatorUp", "StationEntrances", type: "bit", nullable: true, schema: "Metro");

            migrationBuilder.RenameIndex(
                name: "IX_ServiceAlertStations_StationId",
                schema: "app",
                table: "MetroServiceAlertStations",
                newName: "IX_MetroServiceAlertStations_StationId");

            migrationBuilder.RenameIndex(
                name: "IX_ServiceAlerts_StartsAtUtc",
                schema: "app",
                table: "MetroServiceAlerts",
                newName: "IX_MetroServiceAlerts_StartsAtUtc");

            migrationBuilder.RenameIndex(
                name: "IX_ServiceAlertLines_LineId",
                schema: "app",
                table: "MetroServiceAlertLines",
                newName: "IX_MetroServiceAlertLines_LineId");

            migrationBuilder.RenameIndex(
                name: "IX_FavoriteStations_StationId",
                schema: "app",
                table: "MetroFavoriteStations",
                newName: "IX_MetroFavoriteStations_StationId");

            migrationBuilder.AddColumn<bool>(
                name: "IsOperational",
                schema: "Metro",
                table: "TrackSegments",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsOperational",
                schema: "Metro",
                table: "Stations",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "EscalatorDown",
                schema: "Metro",
                table: "StationEntrances",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasAtm",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasCoffeeShop",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasElevator",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasFastFood",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasFreeWifi",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasGroceryStore",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasParking",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasPolice",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasPrayerRoom",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "HasRestroom",
                schema: "Metro",
                table: "StationAmenities",
                type: "bit",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "IsOperational",
                schema: "Metro",
                table: "RouteStops",
                type: "bit",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<bool>(
                name: "IsOperational",
                schema: "Metro",
                table: "Lines",
                type: "bit",
                nullable: false,
                defaultValue: true);

            migrationBuilder.Sql("""
                UPDATE Metro.Lines SET IsOperational = CASE WHEN InfrastructureStatus = 'operational' THEN 1 ELSE 0 END;
                UPDATE Metro.Stations SET IsOperational = CASE WHEN InfrastructureStatus = 'operational' THEN 1 ELSE 0 END;
                UPDATE Metro.TrackSegments SET IsOperational = CASE WHEN Status = 'operational' THEN 1 ELSE 0 END;
                UPDATE stop SET IsOperational = CASE WHEN stop.Status = 'operational'
                    AND (s.InfrastructureStatus <> 'under_construction' OR sl.IsOperational = 1) THEN 1 ELSE 0 END
                FROM Metro.RouteStops stop
                JOIN Metro.Routes r ON r.Id = stop.RouteId
                JOIN Metro.Stations s ON s.Id = stop.StationId
                LEFT JOIN Metro.StationLines sl ON sl.StationId = s.Id AND sl.LineId = r.LineId;

                SELECT StationId,
                    MAX(CASE WHEN Type = 1 THEN CONVERT(tinyint, IsAvailable) END) AS HasRestroom,
                    MAX(CASE WHEN Type = 2 THEN CONVERT(tinyint, IsAvailable) END) AS HasElevator,
                    MAX(CASE WHEN Type = 3 THEN CONVERT(tinyint, IsAvailable) END) AS HasAtm,
                    MAX(CASE WHEN Type = 4 THEN CONVERT(tinyint, IsAvailable) END) AS HasCoffeeShop,
                    MAX(CASE WHEN Type = 5 THEN CONVERT(tinyint, IsAvailable) END) AS HasFastFood,
                    MAX(CASE WHEN Type = 6 THEN CONVERT(tinyint, IsAvailable) END) AS HasGroceryStore,
                    MAX(CASE WHEN Type = 7 THEN CONVERT(tinyint, IsAvailable) END) AS HasFreeWifi,
                    MAX(CASE WHEN Type = 8 THEN CONVERT(tinyint, IsAvailable) END) AS HasPrayerRoom,
                    MAX(CASE WHEN Type = 9 THEN CONVERT(tinyint, IsAvailable) END) AS HasParking,
                    MAX(CASE WHEN Type = 10 THEN CONVERT(tinyint, IsAvailable) END) AS HasPolice
                INTO #Amenities FROM Metro.StationAmenities GROUP BY StationId;
                DELETE FROM Metro.StationAmenities;
                INSERT Metro.StationAmenities (StationId, Type, IsAvailable, IsVerified, HasRestroom, HasElevator, HasAtm, HasCoffeeShop, HasFastFood, HasGroceryStore, HasFreeWifi, HasPrayerRoom, HasParking, HasPolice)
                SELECT StationId, 1, 0, 0, HasRestroom, HasElevator, HasAtm, HasCoffeeShop, HasFastFood, HasGroceryStore, HasFreeWifi, HasPrayerRoom, HasParking, HasPolice FROM #Amenities;
                DROP TABLE #Amenities;
                """);

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "Metro",
                table: "TrackSegments");

            migrationBuilder.DropColumn(
                name: "InfrastructureStatus",
                schema: "Metro",
                table: "Stations");

            migrationBuilder.DropColumn(
                name: "Type",
                schema: "Metro",
                table: "StationAmenities");

            migrationBuilder.DropColumn(
                name: "IsAvailable",
                schema: "Metro",
                table: "StationAmenities");

            migrationBuilder.DropColumn(
                name: "IsVerified",
                schema: "Metro",
                table: "StationAmenities");

            migrationBuilder.DropColumn(
                name: "Status",
                schema: "Metro",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "InfrastructureStatus",
                schema: "Metro",
                table: "Lines");

            migrationBuilder.AddPrimaryKey(
                name: "PK_StationAmenities",
                schema: "Metro",
                table: "StationAmenities",
                column: "StationId");

            migrationBuilder.AddPrimaryKey(
                name: "PK_MetroServiceAlertStations",
                schema: "app",
                table: "MetroServiceAlertStations",
                columns: new[] { "AlertId", "StationId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_MetroServiceAlerts",
                schema: "app",
                table: "MetroServiceAlerts",
                column: "Id");

            migrationBuilder.AddPrimaryKey(
                name: "PK_MetroServiceAlertLines",
                schema: "app",
                table: "MetroServiceAlertLines",
                columns: new[] { "AlertId", "LineId" });

            migrationBuilder.AddPrimaryKey(
                name: "PK_MetroFavoriteStations",
                schema: "app",
                table: "MetroFavoriteStations",
                columns: new[] { "UserId", "StationId" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackSegments_FromStationId_IsOperational",
                schema: "Metro",
                table: "TrackSegments",
                columns: new[] { "FromStationId", "IsOperational" });

            migrationBuilder.CreateIndex(
                name: "IX_TrackSegments_ToStationId_IsOperational",
                schema: "Metro",
                table: "TrackSegments",
                columns: new[] { "ToStationId", "IsOperational" });

            migrationBuilder.AddForeignKey(
                name: "FK_MetroFavoriteStations_AspNetUsers_UserId",
                schema: "app",
                table: "MetroFavoriteStations",
                column: "UserId",
                principalSchema: "Identity",
                principalTable: "AspNetUsers",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MetroFavoriteStations_Stations_StationId",
                schema: "app",
                table: "MetroFavoriteStations",
                column: "StationId",
                principalSchema: "Metro",
                principalTable: "Stations",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_MetroServiceAlertLines_Lines_LineId",
                schema: "app",
                table: "MetroServiceAlertLines",
                column: "LineId",
                principalSchema: "Metro",
                principalTable: "Lines",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_MetroServiceAlertLines_MetroServiceAlerts_AlertId",
                schema: "app",
                table: "MetroServiceAlertLines",
                column: "AlertId",
                principalSchema: "app",
                principalTable: "MetroServiceAlerts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MetroServiceAlertStations_MetroServiceAlerts_AlertId",
                schema: "app",
                table: "MetroServiceAlertStations",
                column: "AlertId",
                principalSchema: "app",
                principalTable: "MetroServiceAlerts",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_MetroServiceAlertStations_Stations_StationId",
                schema: "app",
                table: "MetroServiceAlertStations",
                column: "StationId",
                principalSchema: "Metro",
                principalTable: "Stations",
                principalColumn: "Id");

            migrationBuilder.AddForeignKey(
                name: "FK_StationAmenities_Stations_StationId1",
                schema: "Metro",
                table: "StationAmenities",
                column: "StationId",
                principalSchema: "Metro",
                principalTable: "Stations",
                principalColumn: "Id",
                onDelete: ReferentialAction.Cascade);
        }

        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("Restore the pre-migration backup to recover the original rider metadata.");
    }
}
