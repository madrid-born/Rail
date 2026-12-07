using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Rail.Api.Migrations
{
    /// <inheritdoc />
    public partial class AddCollaborationSchema : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema("COLLABORATION");

            migrationBuilder.Sql("""
                CREATE TABLE [COLLABORATION].[BoardingPositions] (
                    [Id] int IDENTITY(1, 1) NOT NULL,
                    [StationId] int NOT NULL,
                    [TrainConfigurationId] int NOT NULL,
                    [CarriageNumber] int NOT NULL,
                    [DoorNumber] int NOT NULL,
                    CONSTRAINT [PK_BoardingPositions] PRIMARY KEY CLUSTERED ([Id]),
                    CONSTRAINT [UQ_BoardingPositions_Location] UNIQUE NONCLUSTERED
                        ([StationId], [TrainConfigurationId], [CarriageNumber], [DoorNumber]),
                    CONSTRAINT [CK_BoardingPositions_CarriageNumber] CHECK ([CarriageNumber] > 0),
                    CONSTRAINT [CK_BoardingPositions_DoorNumber] CHECK ([DoorNumber] > 0),
                    CONSTRAINT [FK_BoardingPositions_Stations] FOREIGN KEY ([StationId])
                        REFERENCES [Metro].[Stations] ([Id]),
                    CONSTRAINT [FK_BoardingPositions_RouteTrainConfigurations] FOREIGN KEY ([TrainConfigurationId])
                        REFERENCES [Metro].[RouteTrainConfigurations] ([Id])
                );

                CREATE TABLE [COLLABORATION].[BoardingPositionDestinations] (
                    [Id] int IDENTITY(1, 1) NOT NULL,
                    [BoardingPositionId] int NOT NULL,
                    [ToRouteTrainConfigurationId] int NULL,
                    [EscalatorIn] bit NULL,
                    [EscalatorOut] bit NULL,
                    [Elavator] bit NOT NULL CONSTRAINT [DF_BoardingPositionDestinations_Elavator] DEFAULT (0),
                    [Stairs] bit NOT NULL CONSTRAINT [DF_BoardingPositionDestinations_Stairs] DEFAULT (0),
                    CONSTRAINT [PK_BoardingPositionDestinations] PRIMARY KEY CLUSTERED ([Id]),
                    CONSTRAINT [UQ_BoardingPositionDestinations_Target] UNIQUE NONCLUSTERED
                        ([BoardingPositionId], [ToRouteTrainConfigurationId]),
                    CONSTRAINT [FK_BoardingPositionDestinations_BoardingPositions] FOREIGN KEY ([BoardingPositionId])
                        REFERENCES [COLLABORATION].[BoardingPositions] ([Id]) ON DELETE CASCADE,
                    CONSTRAINT [FK_BoardingPositionDestinations_RouteTrainConfigurations]
                        FOREIGN KEY ([ToRouteTrainConfigurationId]) REFERENCES [Metro].[RouteTrainConfigurations] ([Id])
                );

                CREATE TABLE [COLLABORATION].[StationEntrances] (
                    [Id] int IDENTITY(1, 1) NOT NULL,
                    [Code] nvarchar(50) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
                    [Latitude] decimal(10, 7) NULL,
                    [Longitude] decimal(10, 7) NULL,
                    [EscalatorUp] bit NULL,
                    [EscalatorDown] bit NULL,
                    [StationId] int NOT NULL,
                    [Elavator] bit NOT NULL CONSTRAINT [DF_StationEntrances_Elavator] DEFAULT (0),
                    [Stairs] bit NOT NULL CONSTRAINT [DF_StationEntrances_Stairs] DEFAULT (0),
                    CONSTRAINT [PK_StationEntrances] PRIMARY KEY CLUSTERED ([Id]),
                    CONSTRAINT [CK_StationEntrances_Coordinates] CHECK (
                        ([Latitude] IS NULL AND [Longitude] IS NULL) OR
                        ([Latitude] IS NOT NULL AND [Longitude] IS NOT NULL AND
                            [Latitude] BETWEEN -90 AND 90 AND [Longitude] BETWEEN -180 AND 180)),
                    CONSTRAINT [FK_StationEntrances_Stations_StationId] FOREIGN KEY ([StationId])
                        REFERENCES [Metro].[Stations] ([Id]) ON DELETE CASCADE
                );

                CREATE UNIQUE NONCLUSTERED INDEX [IX_StationEntrances_StationId_Code]
                    ON [COLLABORATION].[StationEntrances] ([StationId], [Code]);
                """);

            // Identity stores GUIDs as strings, so the persisted conversion supplies the foreign key.
            migrationBuilder.Sql("""
                CREATE TABLE [COLLABORATION].[__Main__] (
                    [Id] int IDENTITY(1, 1) NOT NULL,
                    [UserId] uniqueidentifier NOT NULL,
                    [TableName] nvarchar(128) NOT NULL,
                    [IdInTable] int NOT NULL,
                    [RequestedDateTime] datetime2 NOT NULL CONSTRAINT [DF___Main___RequestedDateTime] DEFAULT (SYSUTCDATETIME()),
                    [IsRejected] bit NULL,
                    [AcceptanceDateTime] datetime2 NULL,
                    [IdentityUserId] AS (CONVERT(nvarchar(450), [UserId]) COLLATE SQL_Latin1_General_CP1_CI_AS) PERSISTED,
                    CONSTRAINT [PK___Main__] PRIMARY KEY CLUSTERED ([Id]),
                    CONSTRAINT [CK___Main___TableName] CHECK ([TableName] IN
                        (N'BoardingPositions', N'BoardingPositionDestinations', N'StationEntrances')),
                    CONSTRAINT [FK___Main___AspNetUsers] FOREIGN KEY ([IdentityUserId])
                        REFERENCES [Identity].[AspNetUsers] ([Id]) ON DELETE CASCADE
                );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                DROP TABLE [COLLABORATION].[__Main__];
                DROP TABLE [COLLABORATION].[BoardingPositionDestinations];
                DROP TABLE [COLLABORATION].[BoardingPositions];
                DROP TABLE [COLLABORATION].[StationEntrances];
                DROP SCHEMA [COLLABORATION];
                """);
        }
    }
}
