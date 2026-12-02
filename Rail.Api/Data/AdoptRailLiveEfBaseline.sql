SET XACT_ABORT ON;

IF DB_NAME() <> N'Rail_Live'
    THROW 51152, 'This script targets the existing Rail_Live database.', 1;
IF DB_ID(N'Rail_SchemaReference') IS NULL
    THROW 51153, 'Create Rail_SchemaReference on this server using the EF baseline first.', 1;
IF NOT EXISTS (SELECT 1 FROM [Rail_SchemaReference].[dbo].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202090000_CurrentRailSchema')
    THROW 51154, 'The reference database does not have the EF baseline.', 1;

DECLARE @describeSchema nvarchar(max) = N'
    SELECT @schema = (
        SELECT SCHEMA_NAME(o.schema_id) AS [schema], o.name AS [object], o.type,
            TRIM(REPLACE(REPLACE(OBJECT_DEFINITION(o.object_id), CHAR(13), ''''), CHAR(10), '' '')) AS [definition],
            JSON_QUERY((
                SELECT c.name, TYPE_NAME(c.user_type_id) AS [type], c.max_length, c.precision, c.scale,
                    c.collation_name, c.is_nullable, c.is_identity, c.is_computed,
                    CONVERT(nvarchar(128), ic.seed_value) AS identity_seed,
                    CONVERT(nvarchar(128), ic.increment_value) AS identity_increment,
                    dc.definition AS [default], cc.definition AS computed_expression
                FROM sys.columns c
                LEFT JOIN sys.identity_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
                LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
                LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
                WHERE c.object_id = o.object_id
                ORDER BY c.column_id FOR JSON PATH
            )) AS [columns],
            JSON_QUERY((
                SELECT i.name, i.type, i.is_unique, i.is_primary_key, i.is_unique_constraint, i.filter_definition,
                    JSON_QUERY((
                        SELECT COL_NAME(k.object_id, k.column_id) AS [column], k.is_descending_key, k.is_included_column
                        FROM sys.index_columns k
                        WHERE k.object_id = i.object_id AND k.index_id = i.index_id
                        ORDER BY k.index_column_id FOR JSON PATH
                    )) AS [columns]
                FROM sys.indexes i WHERE i.object_id = o.object_id AND i.index_id > 0
                ORDER BY i.name FOR JSON PATH
            )) AS [indexes],
            JSON_QUERY((
                SELECT ch.name, ch.definition, ch.is_disabled, ch.is_not_trusted
                FROM sys.check_constraints ch WHERE ch.parent_object_id = o.object_id
                ORDER BY ch.name FOR JSON PATH
            )) AS [checks],
            JSON_QUERY((
                SELECT f.name, OBJECT_SCHEMA_NAME(f.referenced_object_id) AS referenced_schema,
                    OBJECT_NAME(f.referenced_object_id) AS referenced_table, f.delete_referential_action,
                    f.update_referential_action, f.is_disabled, f.is_not_trusted,
                    JSON_QUERY((
                        SELECT COL_NAME(k.parent_object_id, k.parent_column_id) AS [column],
                            COL_NAME(k.referenced_object_id, k.referenced_column_id) AS referenced_column
                        FROM sys.foreign_key_columns k WHERE k.constraint_object_id = f.object_id
                        ORDER BY k.constraint_column_id FOR JSON PATH
                    )) AS [columns]
                FROM sys.foreign_keys f WHERE f.parent_object_id = o.object_id
                ORDER BY f.name FOR JSON PATH
            )) AS [foreign_keys]
        FROM sys.objects o
        WHERE o.is_ms_shipped = 0 AND o.type IN (''U'', ''V'')
            AND (SCHEMA_NAME(o.schema_id) <> ''dbo'' OR o.name <> ''__EFMigrationsHistory'')
        ORDER BY SCHEMA_NAME(o.schema_id), o.name FOR JSON PATH
    );';

BEGIN TRANSACTION;

IF OBJECT_ID(N'app.Holidays', N'U') IS NULL
BEGIN
    CREATE TABLE [app].[Holidays] (
        [Id] int IDENTITY(1,1) NOT NULL,
        [Date] date NOT NULL,
        [LastAccessed] datetimeoffset(7) NOT NULL,
        [IsHoliday] bit NOT NULL,
        CONSTRAINT [PK_Holidays] PRIMARY KEY ([Id])
    );
    CREATE UNIQUE INDEX [IX_Holidays_Date] ON [app].[Holidays] ([Date]);
END;

DECLARE @liveSchema nvarchar(max), @referenceSchema nvarchar(max);
EXEC sys.sp_executesql @describeSchema, N'@schema nvarchar(max) OUTPUT', @liveSchema OUTPUT;
EXEC [Rail_SchemaReference].sys.sp_executesql @describeSchema, N'@schema nvarchar(max) OUTPUT', @referenceSchema OUTPUT;
IF @liveSchema IS NULL OR @referenceSchema IS NULL
    OR HASHBYTES('SHA2_256', @liveSchema) <> HASHBYTES('SHA2_256', @referenceSchema)
    THROW 51155, 'Rail_Live differs from the EF reference schema. No EF history was added.', 1;

IF OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U') IS NULL
    CREATE TABLE [dbo].[__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );

IF NOT EXISTS (SELECT 1 FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = N'20261202090000_CurrentRailSchema')
    INSERT [dbo].[__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    SELECT [MigrationId], [ProductVersion]
    FROM [Rail_SchemaReference].[dbo].[__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261202090000_CurrentRailSchema';

COMMIT TRANSACTION;
