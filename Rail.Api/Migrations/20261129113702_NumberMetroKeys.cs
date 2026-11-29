using Microsoft.EntityFrameworkCore.Migrations;

namespace Rail.Api.Migrations;

public partial class NumberMetroKeys : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var script = typeof(NumberMetroKeys).Assembly.GetManifestResourceStream(
            "Rail.Api.Migrations.Sql.NumberMetroKeys.sql")
            ?? throw new InvalidOperationException("The Metro key migration script is missing.");
        using var reader = new StreamReader(script);
        var scriptText = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (var batch in scriptText.Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            migrationBuilder.Sql(batch);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the pre-migration backup to revert the Metro key conversion.");
}
