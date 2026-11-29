using Microsoft.EntityFrameworkCore.Migrations;

namespace Rail.Api.Migrations;

public partial class RebuildMetroTimetable : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var script = typeof(RebuildMetroTimetable).Assembly.GetManifestResourceStream(
            "Rail.Api.Migrations.Sql.RebuildMetroTimetable.sql")
            ?? throw new InvalidOperationException("The timetable migration script is missing.");
        using var reader = new StreamReader(script);
        var scriptText = reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal);
        foreach (var batch in scriptText.Split("\nGO\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            migrationBuilder.Sql(batch);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Restore the pre-migration backup to revert the timetable conversion.");
}
