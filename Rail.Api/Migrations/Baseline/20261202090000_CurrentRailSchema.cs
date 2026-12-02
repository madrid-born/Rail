using Microsoft.EntityFrameworkCore.Migrations;

namespace Rail.Api.Migrations;

public partial class CurrentRailSchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0
                AND object_id <> COALESCE(OBJECT_ID(N'dbo.__EFMigrationsHistory', N'U'), 0))
                OR EXISTS (SELECT 1 FROM sys.views WHERE is_ms_shipped = 0)
                THROW 51151, 'CurrentRailSchema requires an empty database. See the database guide to adopt an existing schema.', 1;
            """);

        using var resource = typeof(CurrentRailSchema).Assembly.GetManifestResourceStream(
            "Rail.Api.Migrations.Sql.CurrentRailSchema.sql")
            ?? throw new InvalidOperationException("The Rail baseline schema script is missing.");
        using var reader = new StreamReader(resource);
        var batches = reader.ReadToEnd().ReplaceLineEndings("\n")
            .Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        foreach (var batch in batches)
        {
            var command = batch.StartsWith("CREATE VIEW ", StringComparison.OrdinalIgnoreCase)
                ? "EXEC(N'" + batch.Replace("'", "''", StringComparison.Ordinal) + "');"
                : batch;
            migrationBuilder.Sql(command);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Reverting the baseline would remove the Rail schema and its data.");
}
