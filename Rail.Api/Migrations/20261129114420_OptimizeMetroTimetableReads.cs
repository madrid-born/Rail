using Microsoft.EntityFrameworkCore.Migrations;

namespace Rail.Api.Migrations;

public partial class OptimizeMetroTimetableReads : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE #MetroPreviousTimes (TripId bigint NOT NULL, Sequence smallint NOT NULL,
                StationId int NOT NULL, ArrivalSecond bigint NOT NULL, DepartureSecond bigint NULL,
                PRIMARY KEY (TripId, Sequence));
            INSERT #MetroPreviousTimes
            SELECT TripId, Sequence, StationId, ArrivalSecond, DepartureSecond FROM Metro.TimetableSeconds
            OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);
            """);
        AlterView(migrationBuilder, ReadScript("OptimizeMetroTimetableReads"));
        migrationBuilder.Sql("""
            CREATE TABLE #MetroCurrentTimes (TripId bigint NOT NULL, Sequence smallint NOT NULL,
                StationId int NOT NULL, ArrivalSecond bigint NOT NULL, DepartureSecond bigint NULL,
                PRIMARY KEY (TripId, Sequence));
            INSERT #MetroCurrentTimes
            SELECT TripId, Sequence, StationId, ArrivalSecond, DepartureSecond FROM Metro.TimetableSeconds
            OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);

            IF (SELECT COUNT_BIG(*) FROM #MetroPreviousTimes) <> (SELECT COUNT_BIG(*) FROM #MetroCurrentTimes)
                THROW 51007, 'The timetable view update changed the stop count.', 1;

            DECLARE @Mismatches bigint;
            SELECT @Mismatches = COUNT_BIG(*) FROM #MetroPreviousTimes oldStop
            LEFT JOIN #MetroCurrentTimes newStop ON newStop.TripId = oldStop.TripId AND newStop.Sequence = oldStop.Sequence
            WHERE newStop.TripId IS NULL OR newStop.StationId <> oldStop.StationId
                OR newStop.ArrivalSecond <> oldStop.ArrivalSecond
                OR ISNULL(newStop.DepartureSecond, -1) <> ISNULL(oldStop.DepartureSecond, -1)
            OPTION (MERGE JOIN, MAX_GRANT_PERCENT = 5, MAXDOP 1);
            IF @Mismatches <> 0 THROW 51008, 'The timetable view update changed the stop times.', 1;
            DROP TABLE #MetroPreviousTimes, #MetroCurrentTimes;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        var previous = ReadScript("NumberMetroKeys").Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Single(batch => batch.StartsWith("CREATE VIEW Metro.TimetableSeconds AS", StringComparison.Ordinal));
        AlterView(migrationBuilder, "ALTER" + previous[6..]);
    }

    private static void AlterView(MigrationBuilder migrationBuilder, string sql) =>
        migrationBuilder.Sql("EXEC(N'" + sql.Replace("'", "''", StringComparison.Ordinal) + "');");

    private static string ReadScript(string name)
    {
        using var script = typeof(OptimizeMetroTimetableReads).Assembly.GetManifestResourceStream(
            $"Rail.Api.Migrations.Sql.{name}.sql") ?? throw new InvalidOperationException($"Missing migration script {name}.");
        using var reader = new StreamReader(script);
        return reader.ReadToEnd();
    }
}
