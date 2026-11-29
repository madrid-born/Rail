using Microsoft.EntityFrameworkCore.Migrations;

namespace Rail.Api.Migrations;

public partial class OptimizeScheduleGroupOrigins : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var batch in ReadBatches("OptimizeScheduleGroupOrigins"))
            ExecuteView(migrationBuilder, batch);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        foreach (var batch in ReadBatches("SimplifyMetroStorage").Where(batch =>
                     batch.StartsWith("ALTER VIEW Metro.TimetableSeconds AS", StringComparison.Ordinal)
                     || batch.StartsWith("ALTER VIEW Metro.TimetableTrips AS", StringComparison.Ordinal)))
            ExecuteView(migrationBuilder, batch);
        migrationBuilder.Sql("DROP VIEW Metro.ScheduleGroupOrigins;");
    }

    private static IEnumerable<string> ReadBatches(string name)
    {
        using var stream = typeof(OptimizeScheduleGroupOrigins).Assembly.GetManifestResourceStream(
            $"Rail.Api.Migrations.Sql.{name}.sql") ?? throw new InvalidOperationException($"Missing migration script {name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    private static void ExecuteView(MigrationBuilder builder, string sql) =>
        builder.Sql("EXEC(N'" + sql.Replace("'", "''", StringComparison.Ordinal) + "');");
}
