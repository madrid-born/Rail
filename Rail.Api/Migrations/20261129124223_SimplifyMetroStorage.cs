using Microsoft.EntityFrameworkCore.Migrations;

namespace Rail.Api.Migrations;

public partial class SimplifyMetroStorage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var script = typeof(SimplifyMetroStorage).Assembly.GetManifestResourceStream(
            "Rail.Api.Migrations.Sql.SimplifyMetroStorage.sql")
            ?? throw new InvalidOperationException("The Metro simplification script is missing.");
        using var reader = new StreamReader(script);
        var sql = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (var batch in sql.Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var command = batch.StartsWith("ALTER VIEW", StringComparison.Ordinal)
                ? "EXEC(N'" + batch.Replace("'", "''", StringComparison.Ordinal) + "');"
                : batch;
            migrationBuilder.Sql(command);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the pre-migration backup to recover the removed columns and calendar data.");
}
