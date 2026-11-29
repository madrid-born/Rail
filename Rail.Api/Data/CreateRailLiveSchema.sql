-- Schema-only baseline from Rail5 through RemoveMetroSlugs.
-- Creates database objects without application rows or EF migration history.
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;

IF DB_NAME() <> N'Rail_Live' THROW 51150, 'This schema baseline targets Rail_Live only.', 1;
IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)
    OR EXISTS (SELECT 1 FROM sys.views WHERE is_ms_shipped = 0)
    THROW 51151, 'The Rail_Live schema baseline requires empty tables and views catalogues.', 1;

BEGIN TRANSACTION;
GO

IF SCHEMA_ID(N'Identity') IS NULL EXEC(N'CREATE SCHEMA [Identity]');
GO

IF SCHEMA_ID(N'app') IS NULL EXEC(N'CREATE SCHEMA [app]');
GO

IF SCHEMA_ID(N'Metro') IS NULL EXEC(N'CREATE SCHEMA [Metro]');
GO

IF SCHEMA_ID(N'MetroRead') IS NULL EXEC(N'CREATE SCHEMA [MetroRead]');
GO

CREATE TABLE [Identity].[AspNetRoleClaims] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [RoleId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [ClaimType] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [ClaimValue] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL
);
GO

CREATE TABLE [Identity].[AspNetRoles] (
    [Id] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Name] nvarchar(256) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [NormalizedName] nvarchar(256) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [ConcurrencyStamp] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL
);
GO

CREATE TABLE [Identity].[AspNetUserClaims] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [UserId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [ClaimType] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [ClaimValue] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL
);
GO

CREATE TABLE [Identity].[AspNetUserLogins] (
    [LoginProvider] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [ProviderKey] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [ProviderDisplayName] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [UserId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL
);
GO

CREATE TABLE [Identity].[AspNetUserRoles] (
    [UserId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [RoleId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL
);
GO

CREATE TABLE [Identity].[AspNetUserTokens] (
    [UserId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [LoginProvider] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Name] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Value] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL
);
GO

CREATE TABLE [Identity].[AspNetUsers] (
    [Id] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [UserName] nvarchar(256) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [NormalizedUserName] nvarchar(256) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [Email] nvarchar(256) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [NormalizedEmail] nvarchar(256) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [EmailConfirmed] bit NOT NULL,
    [PasswordHash] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [SecurityStamp] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [ConcurrencyStamp] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [PhoneNumber] nvarchar(max) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [PhoneNumberConfirmed] bit NOT NULL,
    [TwoFactorEnabled] bit NOT NULL,
    [LockoutEnd] datetimeoffset(7) NULL,
    [LockoutEnabled] bit NOT NULL,
    [AccessFailedCount] int NOT NULL
);
GO

CREATE TABLE [Metro].[BoardingPositionDestinations] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [BoardingPositionId] int NOT NULL,
    [ToRouteTrainConfigurationId] int NULL,
    [EscalatorIn] bit NULL,
    [EscalatorOut] bit NULL
);
GO

CREATE TABLE [Metro].[BoardingPositions] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [StationId] int NOT NULL,
    [TrainConfigurationId] int NOT NULL,
    [CarriageNumber] int NOT NULL,
    [DoorNumber] int NOT NULL,
    CONSTRAINT [CK__BoardingP__Carri__3D14070F] CHECK ([CarriageNumber]>(0)),
    CONSTRAINT [CK__BoardingP__DoorN__3E082B48] CHECK ([DoorNumber]>(0))
);
GO

CREATE TABLE [Metro].[Lines] (
    [Id] tinyint NOT NULL,
    [NameFa] nvarchar(100) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [NameEn] nvarchar(100) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Color] char(7) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [IsOperational] bit NOT NULL CONSTRAINT [DF__Lines__IsOperati__3C54ED00] DEFAULT (CONVERT([bit],(1))),
    CONSTRAINT [CK_Lines_Color] CHECK ([Color] like '#[0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f][0-9A-Fa-f]')
);
GO

CREATE TABLE [Metro].[Prices] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [RouteId] int NOT NULL,
    [Amount] int NOT NULL,
    CONSTRAINT [CK_Prices_Amount] CHECK ([Amount]>=(0))
);
GO

CREATE TABLE [Metro].[RouteStops] (
    [Sequence] smallint NOT NULL,
    [IsOperational] bit NOT NULL CONSTRAINT [DF__RouteStop__IsOpe__3B60C8C7] DEFAULT (CONVERT([bit],(0))),
    [RouteId] int NOT NULL,
    [StationId] int NOT NULL,
    CONSTRAINT [CK_RouteStops_Sequence] CHECK ([Sequence]>(0))
);
GO

CREATE TABLE [Metro].[RouteTrainConfigurations] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [RouteId] int NOT NULL,
    [CarriageCount] smallint NOT NULL,
    [DoorsPerCarriage] smallint NULL,
    [DirectionStationId] int NOT NULL,
    CONSTRAINT [CK__RouteTrai__Carri__7F16D496] CHECK ([CarriageCount]>(0)),
    CONSTRAINT [CK__RouteTrai__Doors__000AF8CF] CHECK ([DoorsPerCarriage]>(0))
);
GO

CREATE TABLE [Metro].[Routes] (
    [LineId] tinyint NOT NULL,
    [BranchCode] varchar(50) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [Id] int IDENTITY(1, 1) NOT NULL
);
GO

CREATE TABLE [Metro].[ScheduleGroupStops] (
    [ScheduleGroupId] smallint NOT NULL,
    [Sequence] smallint NOT NULL,
    [StationId] int NOT NULL,
    CONSTRAINT [CK__ScheduleG__Seque__284DF453] CHECK ([Sequence]>(0))
);
GO

CREATE TABLE [Metro].[ScheduleGroups] (
    [Id] smallint IDENTITY(1, 1) NOT NULL,
    [IsBranchService] bit NOT NULL,
    [IsExpress] bit NOT NULL,
    [DirectionStationId] int NOT NULL,
    [RouteId] int NOT NULL,
    [ToTerminalId] int NOT NULL
);
GO

CREATE TABLE [Metro].[ServiceDayTypes] (
    [Code] varchar(30) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Description] nvarchar(300) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [IsOperational] bit NOT NULL CONSTRAINT [DF_ServiceDayTypes_IsOperational] DEFAULT ((1)),
    [Id] int NOT NULL
);
GO

CREATE TABLE [Metro].[StationAmenities] (
    [HasAtm] bit NULL,
    [HasCoffeeShop] bit NULL,
    [HasElevator] bit NULL,
    [HasFastFood] bit NULL,
    [HasFreeWifi] bit NULL,
    [HasGroceryStore] bit NULL,
    [HasParking] bit NULL,
    [HasPolice] bit NULL,
    [HasPrayerRoom] bit NULL,
    [HasRestroom] bit NULL,
    [StationId] int NOT NULL
);
GO

CREATE TABLE [Metro].[StationEntrances] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [Code] nvarchar(50) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Latitude] decimal(10, 7) NULL,
    [Longitude] decimal(10, 7) NULL,
    [EscalatorUp] bit NULL,
    [EscalatorDown] bit NULL,
    [StationId] int NOT NULL,
    CONSTRAINT [CK_StationEntrances_Coordinates] CHECK ([Latitude] IS NULL AND [Longitude] IS NULL OR [Latitude] IS NOT NULL AND [Longitude] IS NOT NULL AND ([Latitude]>=(-90) AND [Latitude]<=(90)) AND ([Longitude]>=(-180) AND [Longitude]<=(180)))
);
GO

CREATE TABLE [Metro].[StationLines] (
    [LineId] tinyint NOT NULL,
    [IsOperational] bit NOT NULL,
    [StationId] int NOT NULL
);
GO

CREATE TABLE [Metro].[Stations] (
    [NameFa] nvarchar(200) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [NameEn] nvarchar(200) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Latitude] decimal(10, 7) NOT NULL,
    [Longitude] decimal(10, 7) NOT NULL,
    [Id] int IDENTITY(1, 1) NOT NULL,
    CONSTRAINT [CK_Stations_Latitude] CHECK ([Latitude]>=(-90) AND [Latitude]<=(90)),
    CONSTRAINT [CK_Stations_Longitude] CHECK ([Longitude]>=(-180) AND [Longitude]<=(180))
);
GO

CREATE TABLE [Metro].[TimeDistance] (
    [ScheduleGroupId] smallint NOT NULL,
    [FromStopSequence] smallint NOT NULL,
    [TravelSeconds] int NOT NULL,
    [DayTypeId] int NOT NULL,
    CONSTRAINT [CK__TimeDista__Trave__30E33A54] CHECK ([TravelSeconds]>=(0))
);
GO

CREATE TABLE [Metro].[TrackSegmentPoints] (
    [TrackSegmentId] int NOT NULL,
    [Sequence] int NOT NULL,
    [Latitude] decimal(10, 7) NOT NULL,
    [Longitude] decimal(10, 7) NOT NULL,
    CONSTRAINT [CK_TrackSegmentPoints_Latitude] CHECK ([Latitude]>=(-90) AND [Latitude]<=(90)),
    CONSTRAINT [CK_TrackSegmentPoints_Longitude] CHECK ([Longitude]>=(-180) AND [Longitude]<=(180)),
    CONSTRAINT [CK_TrackSegmentPoints_Sequence] CHECK ([Sequence]>=(0))
);
GO

CREATE TABLE [Metro].[TrackSegments] (
    [Id] int IDENTITY(1, 1) NOT NULL,
    [FromStationId] int NOT NULL,
    [RouteId] int NOT NULL,
    [ToStationId] int NOT NULL,
    CONSTRAINT [CK_TrackSegments_Endpoints] CHECK ([FromStationId]<>[ToStationId])
);
GO

CREATE TABLE [Metro].[TransferRules] (
    [Id] smallint NOT NULL,
    [FromLineId] tinyint NOT NULL,
    [ToLineId] tinyint NOT NULL,
    [WalkSeconds] smallint NOT NULL,
    [FromRouteId] int NULL,
    [StationId] int NOT NULL,
    [ToRouteId] int NULL,
    CONSTRAINT [CK_TransferRules_DifferentServices] CHECK ([FromLineId]<>[ToLineId] OR [FromRouteId] IS NOT NULL AND [ToRouteId] IS NOT NULL AND [FromRouteId]<>[ToRouteId]),
    CONSTRAINT [CK_TransferRules_WalkSeconds] CHECK ([WalkSeconds]>=(0))
);
GO

CREATE TABLE [Metro].[TravelTimeRules] (
    [ScheduleGroupId] smallint NOT NULL,
    [FromStopSequence] smallint NOT NULL,
    [NextTripIsExpress] bit NOT NULL,
    [ExtraSeconds] int NOT NULL,
    [DayTypeId] int NOT NULL,
    CONSTRAINT [CK__TravelTim__Extra__34B3CB38] CHECK ([ExtraSeconds]>(0))
);
GO

CREATE TABLE [Metro].[Trips] (
    [Id] bigint NOT NULL,
    [ScheduleGroupId] smallint NOT NULL,
    [DepartureTime] time(7) NOT NULL,
    [DepartureDayOffset] tinyint NOT NULL,
    [DayTypeId] int NOT NULL
);
GO

CREATE TABLE [app].[MetroFavoriteStations] (
    [UserId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [AddedAtUtc] datetimeoffset(7) NOT NULL,
    [StationId] int NOT NULL
);
GO

CREATE TABLE [app].[MetroServiceAlertLines] (
    [AlertId] bigint NOT NULL,
    [LineId] tinyint NOT NULL
);
GO

CREATE TABLE [app].[MetroServiceAlertStations] (
    [AlertId] bigint NOT NULL,
    [StationId] int NOT NULL
);
GO

CREATE TABLE [app].[MetroServiceAlerts] (
    [Id] bigint IDENTITY(1, 1) NOT NULL,
    [Severity] tinyint NOT NULL,
    [TitleFa] nvarchar(200) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [TitleEn] nvarchar(200) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [MessageFa] nvarchar(4000) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [MessageEn] nvarchar(4000) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [StartsAtUtc] datetimeoffset(7) NOT NULL,
    [EndsAtUtc] datetimeoffset(7) NULL,
    [PublishedAtUtc] datetimeoffset(7) NULL,
    [SourceUrl] nvarchar(500) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    CONSTRAINT [CK_ServiceAlerts_Dates] CHECK ([EndsAtUtc] IS NULL OR [EndsAtUtc]>[StartsAtUtc]),
    CONSTRAINT [CK_ServiceAlerts_Severity] CHECK ([Severity]>=(1) AND [Severity]<=(4))
);
GO

CREATE TABLE [app].[NoticeDismissals] (
    [NoticeId] uniqueidentifier NOT NULL,
    [UserId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [DismissedAtUtc] datetimeoffset(7) NOT NULL
);
GO

CREATE TABLE [app].[NoticeRecipients] (
    [NoticeId] uniqueidentifier NOT NULL,
    [UserId] nvarchar(450) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL
);
GO

CREATE TABLE [app].[Notices] (
    [Id] uniqueidentifier NOT NULL,
    [Revision] uniqueidentifier NOT NULL,
    [Kind] int NOT NULL,
    [Audience] int NOT NULL,
    [DisplayRule] int NULL,
    [Platform] int NULL,
    [Title] nvarchar(160) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [Message] nvarchar(4000) COLLATE SQL_Latin1_General_CP1_CI_AS NOT NULL,
    [ActionLabel] nvarchar(80) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [ActionUrl] nvarchar(2048) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [TargetVersion] nvarchar(43) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [MinimumSupportedVersion] nvarchar(43) COLLATE SQL_Latin1_General_CP1_CI_AS NULL,
    [Priority] int NOT NULL,
    [Enabled] bit NOT NULL,
    [StartsAtUtc] datetimeoffset(7) NULL,
    [EndsAtUtc] datetimeoffset(7) NULL,
    [CreatedAtUtc] datetimeoffset(7) NOT NULL,
    [UpdatedAtUtc] datetimeoffset(7) NOT NULL,
    [ArchivedAtUtc] datetimeoffset(7) NULL
);
GO

ALTER TABLE [Identity].[AspNetRoleClaims] ADD CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_AspNetRoleClaims_RoleId] ON [Identity].[AspNetRoleClaims] ([RoleId]);
GO

ALTER TABLE [Identity].[AspNetRoles] ADD CONSTRAINT [PK_AspNetRoles] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE UNIQUE NONCLUSTERED INDEX [RoleNameIndex] ON [Identity].[AspNetRoles] ([NormalizedName]) WHERE ([NormalizedName] IS NOT NULL);
GO

ALTER TABLE [Identity].[AspNetUserClaims] ADD CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_AspNetUserClaims_UserId] ON [Identity].[AspNetUserClaims] ([UserId]);
GO

ALTER TABLE [Identity].[AspNetUserLogins] ADD CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY CLUSTERED ([LoginProvider], [ProviderKey]);
GO

CREATE NONCLUSTERED INDEX [IX_AspNetUserLogins_UserId] ON [Identity].[AspNetUserLogins] ([UserId]);
GO

ALTER TABLE [Identity].[AspNetUserRoles] ADD CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY CLUSTERED ([UserId], [RoleId]);
GO

CREATE NONCLUSTERED INDEX [IX_AspNetUserRoles_RoleId] ON [Identity].[AspNetUserRoles] ([RoleId]);
GO

ALTER TABLE [Identity].[AspNetUserTokens] ADD CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY CLUSTERED ([UserId], [LoginProvider], [Name]);
GO

ALTER TABLE [Identity].[AspNetUsers] ADD CONSTRAINT [PK_AspNetUsers] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [EmailIndex] ON [Identity].[AspNetUsers] ([NormalizedEmail]);
GO

CREATE UNIQUE NONCLUSTERED INDEX [UserNameIndex] ON [Identity].[AspNetUsers] ([NormalizedUserName]) WHERE ([NormalizedUserName] IS NOT NULL);
GO

ALTER TABLE [Metro].[BoardingPositionDestinations] ADD CONSTRAINT [PK_BoardingPositionDestinations] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[BoardingPositionDestinations] ADD CONSTRAINT [UQ_BoardingPositionDestinations_Target] UNIQUE NONCLUSTERED ([BoardingPositionId], [ToRouteTrainConfigurationId]);
GO

ALTER TABLE [Metro].[BoardingPositions] ADD CONSTRAINT [PK_BoardingPositions] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[BoardingPositions] ADD CONSTRAINT [UQ_BoardingPositions_Location] UNIQUE NONCLUSTERED ([StationId], [TrainConfigurationId], [CarriageNumber], [DoorNumber]);
GO

ALTER TABLE [Metro].[Lines] ADD CONSTRAINT [PK_Lines] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[Prices] ADD CONSTRAINT [PK_Prices] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[Prices] ADD CONSTRAINT [UQ_Prices_Route] UNIQUE NONCLUSTERED ([RouteId]);
GO

ALTER TABLE [Metro].[RouteStops] ADD CONSTRAINT [PK_RouteStops] PRIMARY KEY CLUSTERED ([RouteId], [Sequence]);
GO

CREATE NONCLUSTERED INDEX [IX_RouteStops_StationId_RouteId_Sequence] ON [Metro].[RouteStops] ([StationId], [RouteId], [Sequence]);
GO

ALTER TABLE [Metro].[RouteTrainConfigurations] ADD CONSTRAINT [PK_RouteTrainConfigurations] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_RouteTrainConfigurations_RouteDirection] ON [Metro].[RouteTrainConfigurations] ([RouteId], [DirectionStationId]);
GO

ALTER TABLE [Metro].[Routes] ADD CONSTRAINT [PK_Routes] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[Routes] ADD CONSTRAINT [AK_Routes_Id_LineId] UNIQUE NONCLUSTERED ([Id], [LineId]);
GO

CREATE NONCLUSTERED INDEX [IX_Routes_LineId] ON [Metro].[Routes] ([LineId]);
GO

ALTER TABLE [Metro].[ScheduleGroupStops] ADD CONSTRAINT [PK_ScheduleGroupStops] PRIMARY KEY CLUSTERED ([ScheduleGroupId], [Sequence]);
GO

ALTER TABLE [Metro].[ScheduleGroups] ADD CONSTRAINT [PK_ServicePatterns] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[ServiceDayTypes] ADD CONSTRAINT [PK_ServiceDayTypes] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[ServiceDayTypes] ADD CONSTRAINT [AK_ServiceDayTypes_Code] UNIQUE NONCLUSTERED ([Code]);
GO

ALTER TABLE [Metro].[StationAmenities] ADD CONSTRAINT [PK_StationAmenities] PRIMARY KEY CLUSTERED ([StationId]);
GO

ALTER TABLE [Metro].[StationEntrances] ADD CONSTRAINT [PK_StationEntrances] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_StationEntrances_StationId_Code] ON [Metro].[StationEntrances] ([StationId], [Code]);
GO

ALTER TABLE [Metro].[StationLines] ADD CONSTRAINT [PK_StationLines] PRIMARY KEY CLUSTERED ([StationId], [LineId]);
GO

CREATE NONCLUSTERED INDEX [IX_StationLines_LineId] ON [Metro].[StationLines] ([LineId]);
GO

ALTER TABLE [Metro].[Stations] ADD CONSTRAINT [PK_Stations] PRIMARY KEY CLUSTERED ([Id]);
GO

ALTER TABLE [Metro].[TimeDistance] ADD CONSTRAINT [PK_TimeDistance] PRIMARY KEY CLUSTERED ([ScheduleGroupId], [DayTypeId], [FromStopSequence]);
GO

ALTER TABLE [Metro].[TrackSegmentPoints] ADD CONSTRAINT [PK_TrackSegmentPoints] PRIMARY KEY CLUSTERED ([TrackSegmentId], [Sequence]);
GO

ALTER TABLE [Metro].[TrackSegments] ADD CONSTRAINT [PK_TrackSegments] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_TrackSegments_FromStationId] ON [Metro].[TrackSegments] ([FromStationId]);
GO

CREATE NONCLUSTERED INDEX [IX_TrackSegments_RouteId] ON [Metro].[TrackSegments] ([RouteId]);
GO

CREATE NONCLUSTERED INDEX [IX_TrackSegments_ToStationId] ON [Metro].[TrackSegments] ([ToStationId]);
GO

ALTER TABLE [Metro].[TransferRules] ADD CONSTRAINT [PK_TransferRules] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_TransferRules_FromRouteId_FromLineId] ON [Metro].[TransferRules] ([FromRouteId], [FromLineId]);
GO

CREATE UNIQUE NONCLUSTERED INDEX [IX_TransferRules_StationId_FromLineId_ToLineId_FromRouteId_ToRouteId] ON [Metro].[TransferRules] ([StationId], [FromLineId], [ToLineId], [FromRouteId], [ToRouteId]);
GO

CREATE NONCLUSTERED INDEX [IX_TransferRules_StationId_ToLineId] ON [Metro].[TransferRules] ([StationId], [ToLineId]);
GO

CREATE NONCLUSTERED INDEX [IX_TransferRules_ToRouteId_ToLineId] ON [Metro].[TransferRules] ([ToRouteId], [ToLineId]);
GO

ALTER TABLE [Metro].[TravelTimeRules] ADD CONSTRAINT [PK_TravelTimeRules] PRIMARY KEY CLUSTERED ([ScheduleGroupId], [DayTypeId], [FromStopSequence], [NextTripIsExpress]);
GO

ALTER TABLE [Metro].[Trips] ADD CONSTRAINT [PK_TimetableTrips] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_TimetableTrips_GroupDayDeparture] ON [Metro].[Trips] ([ScheduleGroupId], [DayTypeId], [DepartureDayOffset], [DepartureTime], [Id]);
GO

ALTER TABLE [app].[MetroFavoriteStations] ADD CONSTRAINT [PK_MetroFavoriteStations] PRIMARY KEY NONCLUSTERED ([UserId], [StationId]);
GO

CREATE NONCLUSTERED INDEX [IX_MetroFavoriteStations_StationId] ON [app].[MetroFavoriteStations] ([StationId]);
GO

ALTER TABLE [app].[MetroServiceAlertLines] ADD CONSTRAINT [PK_MetroServiceAlertLines] PRIMARY KEY CLUSTERED ([AlertId], [LineId]);
GO

CREATE NONCLUSTERED INDEX [IX_MetroServiceAlertLines_LineId] ON [app].[MetroServiceAlertLines] ([LineId]);
GO

ALTER TABLE [app].[MetroServiceAlertStations] ADD CONSTRAINT [PK_MetroServiceAlertStations] PRIMARY KEY CLUSTERED ([AlertId], [StationId]);
GO

CREATE NONCLUSTERED INDEX [IX_MetroServiceAlertStations_StationId] ON [app].[MetroServiceAlertStations] ([StationId]);
GO

ALTER TABLE [app].[MetroServiceAlerts] ADD CONSTRAINT [PK_MetroServiceAlerts] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_MetroServiceAlerts_StartsAtUtc] ON [app].[MetroServiceAlerts] ([StartsAtUtc]) WHERE ([PublishedAtUtc] IS NOT NULL);
GO

ALTER TABLE [app].[NoticeDismissals] ADD CONSTRAINT [PK_NoticeDismissals] PRIMARY KEY NONCLUSTERED ([NoticeId], [UserId]);
GO

CREATE NONCLUSTERED INDEX [IX_NoticeDismissals_UserId] ON [app].[NoticeDismissals] ([UserId]);
GO

ALTER TABLE [app].[NoticeRecipients] ADD CONSTRAINT [PK_NoticeRecipients] PRIMARY KEY NONCLUSTERED ([NoticeId], [UserId]);
GO

CREATE NONCLUSTERED INDEX [IX_NoticeRecipients_UserId] ON [app].[NoticeRecipients] ([UserId]);
GO

ALTER TABLE [app].[Notices] ADD CONSTRAINT [PK_Notices] PRIMARY KEY CLUSTERED ([Id]);
GO

CREATE NONCLUSTERED INDEX [IX_Notices_Enabled_ArchivedAtUtc_Platform] ON [app].[Notices] ([Enabled], [ArchivedAtUtc], [Platform]);
GO

ALTER TABLE [Identity].[AspNetRoleClaims] WITH CHECK ADD CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId]
    FOREIGN KEY ([RoleId]) REFERENCES [Identity].[AspNetRoles] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Identity].[AspNetUserClaims] WITH CHECK ADD CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId]
    FOREIGN KEY ([UserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Identity].[AspNetUserLogins] WITH CHECK ADD CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId]
    FOREIGN KEY ([UserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Identity].[AspNetUserRoles] WITH CHECK ADD CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId]
    FOREIGN KEY ([RoleId]) REFERENCES [Identity].[AspNetRoles] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Identity].[AspNetUserRoles] WITH CHECK ADD CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId]
    FOREIGN KEY ([UserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Identity].[AspNetUserTokens] WITH CHECK ADD CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId]
    FOREIGN KEY ([UserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[BoardingPositionDestinations] WITH CHECK ADD CONSTRAINT [FK__BoardingP__Board__41D8BC2C]
    FOREIGN KEY ([BoardingPositionId]) REFERENCES [Metro].[BoardingPositions] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[BoardingPositionDestinations] WITH CHECK ADD CONSTRAINT [FK__BoardingP__ToRou__42CCE065]
    FOREIGN KEY ([ToRouteTrainConfigurationId]) REFERENCES [Metro].[RouteTrainConfigurations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[BoardingPositions] WITH CHECK ADD CONSTRAINT [FK__BoardingP__Stati__3B2BBE9D]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[BoardingPositions] WITH CHECK ADD CONSTRAINT [FK__BoardingP__Train__3C1FE2D6]
    FOREIGN KEY ([TrainConfigurationId]) REFERENCES [Metro].[RouteTrainConfigurations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[Prices] WITH CHECK ADD CONSTRAINT [FK__Prices__RouteId__795DFB40]
    FOREIGN KEY ([RouteId]) REFERENCES [Metro].[Routes] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[RouteStops] WITH CHECK ADD CONSTRAINT [FK_RouteStops_Routes_RouteId]
    FOREIGN KEY ([RouteId]) REFERENCES [Metro].[Routes] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[RouteStops] WITH CHECK ADD CONSTRAINT [FK_RouteStops_Stations_StationId]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[RouteTrainConfigurations] WITH CHECK ADD CONSTRAINT [FK_RouteTrainConfigurations_DirectionStation]
    FOREIGN KEY ([DirectionStationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[RouteTrainConfigurations] WITH CHECK ADD CONSTRAINT [FK__RouteTrai__Route__7E22B05D]
    FOREIGN KEY ([RouteId]) REFERENCES [Metro].[Routes] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[Routes] WITH CHECK ADD CONSTRAINT [FK_Routes_Lines_LineId]
    FOREIGN KEY ([LineId]) REFERENCES [Metro].[Lines] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[ScheduleGroupStops] WITH CHECK ADD CONSTRAINT [FK__ScheduleG__Sched__2759D01A]
    FOREIGN KEY ([ScheduleGroupId]) REFERENCES [Metro].[ScheduleGroups] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[ScheduleGroupStops] WITH CHECK ADD CONSTRAINT [FK__ScheduleG__Stati__2942188C]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[ScheduleGroups] WITH CHECK ADD CONSTRAINT [FK__ScheduleG__Direc__247D636F]
    FOREIGN KEY ([DirectionStationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[ScheduleGroups] WITH CHECK ADD CONSTRAINT [FK__ScheduleG__Route__21A0F6C4]
    FOREIGN KEY ([RouteId]) REFERENCES [Metro].[Routes] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[ScheduleGroups] WITH CHECK ADD CONSTRAINT [FK__ScheduleG__ToTer__23893F36]
    FOREIGN KEY ([ToTerminalId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[StationAmenities] WITH CHECK ADD CONSTRAINT [FK_StationAmenities_Stations_StationId1]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[StationEntrances] WITH CHECK ADD CONSTRAINT [FK_StationEntrances_Stations_StationId]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[StationLines] WITH CHECK ADD CONSTRAINT [FK_StationLines_Lines_LineId]
    FOREIGN KEY ([LineId]) REFERENCES [Metro].[Lines] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[StationLines] WITH CHECK ADD CONSTRAINT [FK_StationLines_Stations_StationId]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TimeDistance] WITH CHECK ADD CONSTRAINT [FK_TimeDistance_ServiceDayTypes_DayTypeId]
    FOREIGN KEY ([DayTypeId]) REFERENCES [Metro].[ServiceDayTypes] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TimeDistance] WITH CHECK ADD CONSTRAINT [FK_TimeDistance_SourceStop]
    FOREIGN KEY ([ScheduleGroupId], [FromStopSequence]) REFERENCES [Metro].[ScheduleGroupStops] ([ScheduleGroupId], [Sequence])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TrackSegmentPoints] WITH CHECK ADD CONSTRAINT [FK_TrackSegmentPoints_TrackSegments_TrackSegmentId]
    FOREIGN KEY ([TrackSegmentId]) REFERENCES [Metro].[TrackSegments] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TrackSegments] WITH CHECK ADD CONSTRAINT [FK_TrackSegments_Routes_RouteId]
    FOREIGN KEY ([RouteId]) REFERENCES [Metro].[Routes] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TrackSegments] WITH CHECK ADD CONSTRAINT [FK_TrackSegments_Stations_FromStationId]
    FOREIGN KEY ([FromStationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TrackSegments] WITH CHECK ADD CONSTRAINT [FK_TrackSegments_Stations_ToStationId]
    FOREIGN KEY ([ToStationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TransferRules] WITH CHECK ADD CONSTRAINT [FK_TransferRules_Routes_FromRouteId_FromLineId]
    FOREIGN KEY ([FromRouteId], [FromLineId]) REFERENCES [Metro].[Routes] ([Id], [LineId])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TransferRules] WITH CHECK ADD CONSTRAINT [FK_TransferRules_Routes_ToRouteId_ToLineId]
    FOREIGN KEY ([ToRouteId], [ToLineId]) REFERENCES [Metro].[Routes] ([Id], [LineId])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TransferRules] WITH CHECK ADD CONSTRAINT [FK_TransferRules_StationLines_StationId_FromLineId]
    FOREIGN KEY ([StationId], [FromLineId]) REFERENCES [Metro].[StationLines] ([StationId], [LineId])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TransferRules] WITH CHECK ADD CONSTRAINT [FK_TransferRules_StationLines_StationId_ToLineId]
    FOREIGN KEY ([StationId], [ToLineId]) REFERENCES [Metro].[StationLines] ([StationId], [LineId])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[TravelTimeRules] WITH CHECK ADD CONSTRAINT [FK_TravelTimeRules_TimeDistance]
    FOREIGN KEY ([ScheduleGroupId], [DayTypeId], [FromStopSequence]) REFERENCES [Metro].[TimeDistance] ([ScheduleGroupId], [DayTypeId], [FromStopSequence])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[Trips] WITH CHECK ADD CONSTRAINT [FK_Trips_ServiceDayTypes_DayTypeId]
    FOREIGN KEY ([DayTypeId]) REFERENCES [Metro].[ServiceDayTypes] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [Metro].[Trips] WITH CHECK ADD CONSTRAINT [FK__Trips__ScheduleG__2C1E8537]
    FOREIGN KEY ([ScheduleGroupId]) REFERENCES [Metro].[ScheduleGroups] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[MetroFavoriteStations] WITH CHECK ADD CONSTRAINT [FK_MetroFavoriteStations_AspNetUsers_UserId]
    FOREIGN KEY ([UserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[MetroFavoriteStations] WITH CHECK ADD CONSTRAINT [FK_MetroFavoriteStations_Stations_StationId]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[MetroServiceAlertLines] WITH CHECK ADD CONSTRAINT [FK_MetroServiceAlertLines_Lines_LineId]
    FOREIGN KEY ([LineId]) REFERENCES [Metro].[Lines] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[MetroServiceAlertLines] WITH CHECK ADD CONSTRAINT [FK_MetroServiceAlertLines_MetroServiceAlerts_AlertId]
    FOREIGN KEY ([AlertId]) REFERENCES [app].[MetroServiceAlerts] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[MetroServiceAlertStations] WITH CHECK ADD CONSTRAINT [FK_MetroServiceAlertStations_MetroServiceAlerts_AlertId]
    FOREIGN KEY ([AlertId]) REFERENCES [app].[MetroServiceAlerts] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[MetroServiceAlertStations] WITH CHECK ADD CONSTRAINT [FK_MetroServiceAlertStations_Stations_StationId]
    FOREIGN KEY ([StationId]) REFERENCES [Metro].[Stations] ([Id])
    ON DELETE NO ACTION ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[NoticeDismissals] WITH CHECK ADD CONSTRAINT [FK_NoticeDismissals_AspNetUsers_UserId]
    FOREIGN KEY ([UserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[NoticeDismissals] WITH CHECK ADD CONSTRAINT [FK_NoticeDismissals_Notices_NoticeId]
    FOREIGN KEY ([NoticeId]) REFERENCES [app].[Notices] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[NoticeRecipients] WITH CHECK ADD CONSTRAINT [FK_NoticeRecipients_AspNetUsers_UserId]
    FOREIGN KEY ([UserId]) REFERENCES [Identity].[AspNetUsers] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

ALTER TABLE [app].[NoticeRecipients] WITH CHECK ADD CONSTRAINT [FK_NoticeRecipients_Notices_NoticeId]
    FOREIGN KEY ([NoticeId]) REFERENCES [app].[Notices] ([Id])
    ON DELETE CASCADE ON UPDATE NO ACTION;
GO

CREATE VIEW Metro.ScheduleGroupOrigins AS
SELECT stops.ScheduleGroupId, stops.StationId
FROM Metro.ScheduleGroupStops stops
JOIN (SELECT ScheduleGroupId, MIN(Sequence) AS Sequence
    FROM Metro.ScheduleGroupStops GROUP BY ScheduleGroupId) firstSequence
    ON firstSequence.ScheduleGroupId = stops.ScheduleGroupId AND firstSequence.Sequence = stops.Sequence;
GO

CREATE VIEW Metro.TimetableSeconds AS
WITH GroupDays AS (
    SELECT DISTINCT ScheduleGroupId, DayTypeId FROM Metro.Trips
), PatternStops AS (
    SELECT gd.ScheduleGroupId, gd.DayTypeId, s.Sequence, s.StationId,
        ROW_NUMBER() OVER (
            PARTITION BY gd.ScheduleGroupId, gd.DayTypeId ORDER BY s.Sequence) AS StopNumber,
        COUNT(*) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId) AS StopCount,
        COUNT(d.TravelSeconds) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId) AS LegCount,
        SUM(CONVERT(bigint, d.TravelSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousTravel,
        SUM(CONVERT(bigint, ruleAfterLocal.ExtraSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousExtraAfterLocal,
        SUM(CONVERT(bigint, ruleAfterExpress.ExtraSeconds)) OVER (PARTITION BY gd.ScheduleGroupId, gd.DayTypeId
            ORDER BY s.Sequence ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS PreviousExtraAfterExpress
    FROM GroupDays gd
    JOIN Metro.ScheduleGroupStops s ON s.ScheduleGroupId = gd.ScheduleGroupId
    LEFT JOIN Metro.TimeDistance d ON d.ScheduleGroupId = gd.ScheduleGroupId AND d.DayTypeId = gd.DayTypeId
        AND d.FromStopSequence = s.Sequence
    LEFT JOIN Metro.TravelTimeRules ruleAfterLocal ON ruleAfterLocal.ScheduleGroupId = d.ScheduleGroupId
        AND ruleAfterLocal.DayTypeId = d.DayTypeId AND ruleAfterLocal.FromStopSequence = d.FromStopSequence
        AND ruleAfterLocal.NextTripIsExpress = 0
    LEFT JOIN Metro.TravelTimeRules ruleAfterExpress ON ruleAfterExpress.ScheduleGroupId = d.ScheduleGroupId
        AND ruleAfterExpress.DayTypeId = d.DayTypeId AND ruleAfterExpress.FromStopSequence = d.FromStopSequence
        AND ruleAfterExpress.NextTripIsExpress = 1
), ServicePatterns AS (
    SELECT g.Id, g.RouteId, g.ToTerminalId, g.DirectionStationId, g.IsExpress, firstStop.StationId AS OriginStationId
    FROM Metro.ScheduleGroups g
    JOIN Metro.ScheduleGroupOrigins firstStop ON firstStop.ScheduleGroupId = g.Id
), AffectedServices AS (
    SELECT DISTINCT g.RouteId, g.OriginStationId, g.ToTerminalId, g.DirectionStationId, r.DayTypeId
    FROM Metro.TravelTimeRules r JOIN ServicePatterns g ON g.Id = r.ScheduleGroupId
), FollowingTrains AS (
    SELECT t.Id, LEAD(g.IsExpress) OVER (
        PARTITION BY g.RouteId, t.DayTypeId, g.OriginStationId, g.ToTerminalId, g.DirectionStationId
        ORDER BY t.DepartureDayOffset, t.DepartureTime, t.Id) AS NextTripIsExpress
    FROM Metro.Trips t JOIN ServicePatterns g ON g.Id = t.ScheduleGroupId
    JOIN AffectedServices a ON a.RouteId = g.RouteId AND a.DayTypeId = t.DayTypeId
        AND a.OriginStationId = g.OriginStationId AND a.ToTerminalId = g.ToTerminalId
        AND a.DirectionStationId = g.DirectionStationId
), StopOffsets AS (
    SELECT t.Id AS TripId, p.Sequence, p.StationId, p.StopNumber, p.StopCount,
        DATEDIFF_BIG(second, CONVERT(time, '00:00'), t.DepartureTime) + 86400 * t.DepartureDayOffset AS OriginDeparture,
        p.PreviousTravel + COALESCE(CASE f.NextTripIsExpress
            WHEN 1 THEN p.PreviousExtraAfterExpress WHEN 0 THEN p.PreviousExtraAfterLocal END, 0) AS Travel
    FROM Metro.Trips t
    JOIN Metro.ServiceDayTypes dt ON dt.Id = t.DayTypeId AND dt.IsOperational = 1
    JOIN PatternStops p ON p.ScheduleGroupId = t.ScheduleGroupId AND p.DayTypeId = t.DayTypeId
        AND p.LegCount = p.StopCount - 1
    LEFT JOIN FollowingTrains f ON f.Id = t.Id
)
SELECT TripId, Sequence, StationId, StopNumber, StopCount,
    CASE WHEN StopNumber = 1 THEN OriginDeparture - 30
        ELSE OriginDeparture + Travel + (StopNumber - 2) * 30 END AS ArrivalSecond,
    CASE WHEN StopNumber = StopCount THEN NULL WHEN StopNumber = 1 THEN OriginDeparture
        ELSE OriginDeparture + Travel + (StopNumber - 1) * 30 END AS DepartureSecond
FROM StopOffsets;
GO

-- The read models use decimal text for IDs because browser URLs and route
-- parameters are strings. Every identifier comes from the integer storage key.
CREATE VIEW MetroRead.Stations AS
SELECT CONVERT(varchar(11), s.Id) AS Id, s.NameFa, s.NameEn, s.Latitude, s.Longitude,
    CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM Metro.StationLines sl WHERE sl.StationId = s.Id AND sl.IsOperational = 1)
        THEN 1 ELSE 0 END) AS IsOperational
FROM Metro.Stations s;
GO

CREATE VIEW MetroRead.Routes AS
SELECT CONVERT(varchar(11), Id) AS Id, LineId, BranchCode FROM Metro.Routes;
GO

CREATE VIEW MetroRead.StationLines AS
SELECT CONVERT(varchar(11), StationId) AS StationId, LineId, IsOperational FROM Metro.StationLines;
GO

CREATE VIEW MetroRead.RouteStops AS
SELECT CONVERT(varchar(11), RouteId) AS RouteId, Sequence, CONVERT(varchar(11), StationId) AS StationId, IsOperational
FROM Metro.RouteStops;
GO

CREATE VIEW MetroRead.TrackSegments AS
SELECT seg.Id, CONVERT(varchar(11), seg.RouteId) AS RouteId,
    CONVERT(varchar(11), seg.FromStationId) AS FromStationId, CONVERT(varchar(11), seg.ToStationId) AS ToStationId,
    CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM Metro.TrackSegmentPoints p WHERE p.TrackSegmentId = seg.Id)
        THEN 1 ELSE 0 END) AS IsOperational
FROM Metro.TrackSegments seg;
GO

CREATE VIEW MetroRead.TransferRules AS
SELECT Id, CONVERT(varchar(11), StationId) AS StationId, FromLineId, ToLineId,
    CONVERT(varchar(11), FromRouteId) AS FromRouteId, CONVERT(varchar(11), ToRouteId) AS ToRouteId, WalkSeconds
FROM Metro.TransferRules;
GO

CREATE VIEW MetroRead.ScheduleGroups AS
SELECT g.Id, CONVERT(varchar(11), g.RouteId) AS RouteId, g.IsBranchService,
    CONVERT(varchar(11), origins.StationId) AS FromTerminalId, CONVERT(varchar(11), g.ToTerminalId) AS ToTerminalId
FROM Metro.ScheduleGroups g JOIN Metro.ScheduleGroupOrigins origins ON origins.ScheduleGroupId = g.Id;
GO

CREATE VIEW MetroRead.StationAmenities AS
SELECT CONVERT(varchar(11), StationId) AS StationId, HasRestroom, HasElevator, HasAtm, HasCoffeeShop, HasFastFood,
    HasGroceryStore, HasFreeWifi, HasPrayerRoom, HasParking, HasPolice
FROM Metro.StationAmenities;
GO

CREATE VIEW MetroRead.StationEntrances AS
SELECT Id, CONVERT(varchar(11), StationId) AS StationId, Code, Latitude, Longitude, EscalatorUp, EscalatorDown
FROM Metro.StationEntrances;
GO

CREATE VIEW MetroRead.ServiceAlertStations AS
SELECT AlertId, CONVERT(varchar(11), StationId) AS StationId FROM app.MetroServiceAlertStations;
GO

CREATE VIEW MetroRead.FavoriteStations AS
SELECT UserId, CONVERT(varchar(11), StationId) AS StationId, AddedAtUtc FROM app.MetroFavoriteStations;
GO

CREATE VIEW Metro.TimetableStops AS
SELECT TripId, Sequence, CONVERT(varchar(11), StationId) AS StationId,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (ArrivalSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(smallint, (ArrivalSecond - (ArrivalSecond % 86400 + 86400) % 86400) / 86400) AS ArrivalDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, (DepartureSecond % 86400 + 86400) % 86400), CONVERT(datetime2, '20000101'))) AS DepartureTime,
    CONVERT(tinyint, DepartureSecond / 86400) AS DepartureDayOffset
FROM Metro.TimetableSeconds;
GO

CREATE VIEW Metro.TimetableTrips AS
SELECT t.Id, t.ScheduleGroupId, dt.Code AS DayTypeCode,
    CONVERT(varchar(11), g.DirectionStationId) AS DirectionStationId,
    CONVERT(varchar(11), origins.StationId) AS OriginStationId,
    CONVERT(varchar(11), g.ToTerminalId) AS DestinationStationId, g.IsExpress,
    t.DepartureTime, t.DepartureDayOffset,
    CONVERT(time(7), DATEADD(second, CONVERT(int, s.ArrivalSecond % 86400), CONVERT(datetime2, '20000101'))) AS ArrivalTime,
    CONVERT(tinyint, s.ArrivalSecond / 86400) AS ArrivalDayOffset
FROM Metro.Trips t
JOIN Metro.ScheduleGroups g ON g.Id = t.ScheduleGroupId
JOIN Metro.ServiceDayTypes dt ON dt.Id = t.DayTypeId
JOIN Metro.ScheduleGroupOrigins origins ON origins.ScheduleGroupId = g.Id
JOIN Metro.TimetableSeconds s ON s.TripId = t.Id AND s.StopNumber = s.StopCount;
GO

COMMIT TRANSACTION;
GO
