using Microsoft.EntityFrameworkCore.Migrations;

namespace Rail.Api.Migrations;

public partial class RemoveMetroSlugs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var script = typeof(RemoveMetroSlugs).Assembly.GetManifestResourceStream(
            "Rail.Api.Migrations.Sql.RemoveMetroSlugs.sql")
            ?? throw new InvalidOperationException("The Metro identifier migration script is missing.");
        using var reader = new StreamReader(script);
        var sql = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (var batch in sql.Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Run each ALTER VIEW in its own batch with both direct and scripted migrations.
            var command = batch.Contains("ALTER VIEW ", StringComparison.Ordinal)
                ? "EXEC(N'" + batch.Replace("'", "''", StringComparison.Ordinal) + "');"
                : batch;
            migrationBuilder.Sql(command);
        }
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the pre-migration backup to recover the removed slugs.");
}
