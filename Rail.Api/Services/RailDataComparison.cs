using System.Data;
using System.Globalization;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace Rail.Api.Services;

public sealed partial class RailDataComparison(RailDataGitHub github, IConfiguration configuration)
{
    private const int SchemaIssueLimit = 40;

    public async Task<RailDataSchemaReport> CheckSchemaAsync(CancellationToken cancellationToken)
    {
        var snapshot = await github.ReadAsync(cancellationToken);
        await using var connection = await ConnectAsync(cancellationToken);
        var tables = await ReadSchemaAsync(connection, null, cancellationToken);
        return Prepare(snapshot, connection.Database, tables).Report;
    }

    public async Task<RailDataDifferenceReport> CompareAsync(int offset, int limit, CancellationToken cancellationToken)
    {
        var snapshot = await github.ReadAsync(cancellationToken);
        await using var connection = await ConnectAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var tables = await ReadSchemaAsync(connection, transaction, cancellationToken);
        var prepared = Prepare(snapshot, connection.Database, tables);
        var counts = new List<RailDataTableDifference>();
        var details = new List<RailDataRowDifference>();
        long total = 0;

        foreach (var table in tables.Where(table => prepared.Rows.ContainsKey(table.Name)))
        {
            var gitHubRows = prepared.Rows[table.Name];
            var databaseRows = await ReadRowsAsync(connection, transaction, table, cancellationToken);
            var onlyGitHub = 0;
            var onlyDatabase = 0;
            var changed = 0;
            foreach (var key in gitHubRows.Keys.Union(databaseRows.Keys).Order(StringComparer.Ordinal))
            {
                var inGitHub = gitHubRows.TryGetValue(key, out var githubRow);
                var inDatabase = databaseRows.TryGetValue(key, out var databaseRow);
                if (!inDatabase)
                {
                    onlyGitHub++;
                    Add("onlyInGitHub", githubRow!, githubRow, null, []);
                }
                else if (!inGitHub)
                {
                    onlyDatabase++;
                    Add("onlyInDatabase", databaseRow!, null, databaseRow, []);
                }
                else
                {
                    var columns = table.Columns.Where(column => !SameValue(
                            column, githubRow![column.Name], databaseRow![column.Name]))
                        .Select(column => new RailDataColumnDifference(column.Name, githubRow![column.Name], databaseRow![column.Name]))
                        .ToArray();
                    if (columns.Length == 0) continue;
                    changed++;
                    Add("changed", githubRow!, null, null, columns);
                }
            }

            counts.Add(new RailDataTableDifference(table.Name, gitHubRows.Count, databaseRows.Count,
                onlyGitHub, onlyDatabase, changed));
            continue;

            void Add(string kind, Dictionary<string, object?> row, Dictionary<string, object?>? gitHub,
                Dictionary<string, object?>? database, RailDataColumnDifference[] columns)
            {
                if (total++ < offset || details.Count >= limit) return;
                var primaryKey = table.Key.ToDictionary(column => column.Name, column => row[column.Name]);
                details.Add(new RailDataRowDifference(table.Name, kind, primaryKey, gitHub, database, columns));
            }
        }

        await transaction.CommitAsync(cancellationToken);
        var skippedTables = prepared.Report.Tables.Where(table => !table.Compatible).Select(table => table.Table).ToArray();
        return new RailDataDifferenceReport(prepared.Report, prepared.Report.Compatible, skippedTables, counts.ToArray(),
            total, offset, limit, (long)offset + details.Count < total, details.ToArray());
    }

    private async Task<SqlConnection> ConnectAsync(CancellationToken cancellationToken)
    {
        var connectionString = configuration.GetConnectionString("RailDataComparison")
            ?? configuration.GetConnectionString("DefaultConnection2")
            ?? configuration.GetConnectionString("DefaultConnection");
        var connection = new SqlConnection(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static async Task<MetroTable[]> ReadSchemaAsync(SqlConnection connection, SqlTransaction? transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand("""
            SELECT tables.name, columns.name, TYPE_NAME(columns.system_type_id), columns.max_length,
                columns.precision, columns.scale, columns.is_nullable, COALESCE(keys.key_ordinal, 0), columns.is_identity
            FROM sys.tables tables
            JOIN sys.columns columns ON columns.object_id = tables.object_id
            LEFT JOIN sys.key_constraints pk ON pk.parent_object_id = tables.object_id AND pk.type = 'PK'
            LEFT JOIN sys.index_columns keys ON keys.object_id = columns.object_id
                AND keys.index_id = pk.unique_index_id AND keys.column_id = columns.column_id
            WHERE tables.schema_id = SCHEMA_ID(N'Metro')
            ORDER BY tables.name, columns.column_id
            OPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);
            """, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var tableColumns = new Dictionary<string, List<MetroColumn>>(StringComparer.OrdinalIgnoreCase);
        while (await reader.ReadAsync(cancellationToken))
        {
            var table = reader.GetString(0);
            if (!tableColumns.TryGetValue(table, out var columns))
            {
                columns = [];
                tableColumns.Add(table, columns);
            }
            columns.Add(new MetroColumn(reader.GetString(1), reader.GetString(2), reader.GetInt16(3), reader.GetByte(4),
                reader.GetByte(5), reader.GetBoolean(6), Convert.ToInt32(reader.GetValue(7), CultureInfo.InvariantCulture),
                reader.GetBoolean(8)));
        }
        return tableColumns.Select(table => new MetroTable(table.Key, table.Value.ToArray(),
            table.Value.Where(column => column.KeyOrdinal > 0).OrderBy(column => column.KeyOrdinal).ToArray())).ToArray();
    }

    private static async Task<Dictionary<string, Dictionary<string, object?>>> ReadRowsAsync(
        SqlConnection connection, SqlTransaction transaction, MetroTable table, CancellationToken cancellationToken,
        bool lockForReplace = false)
    {
        // Names come only from SQL Server's Metro catalog. GitHub file and field names never enter SQL text.
        var columns = string.Join(", ", table.Columns.Select(column => QuoteIdentifier(column.Name)));
        var lockHint = lockForReplace ? " WITH (TABLOCKX, HOLDLOCK)" : "";
        await using var command = new SqlCommand($"SELECT {columns} FROM [Metro].{QuoteIdentifier(table.Name)}{lockHint}",
            connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        var rows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
        while (await reader.ReadAsync(cancellationToken))
        {
            var row = new Dictionary<string, object?>(StringComparer.Ordinal);
            for (var index = 0; index < table.Columns.Length; index++)
            {
                var value = reader.GetValue(index);
                row.Add(table.Columns[index].Name, value switch
                {
                    DBNull => null,
                    byte or short or int => Convert.ToInt64(value, CultureInfo.InvariantCulture),
                    TimeSpan time => TimeOnly.FromTimeSpan(time).ToString("O", CultureInfo.InvariantCulture),
                    _ => value
                });
            }
            rows.Add(Key(table, row), row);
        }
        return rows;
    }

    private static (RailDataSchemaReport Report, Dictionary<string, Dictionary<string, Dictionary<string, object?>>> Rows)
        Prepare(RailDataSnapshot snapshot, string database, MetroTable[] tables)
    {
        var reports = new List<RailDataTableSchema>();
        var tableRows = new Dictionary<string, Dictionary<string, Dictionary<string, object?>>>(StringComparer.Ordinal);
        foreach (var table in tables)
        {
            var issues = new List<RailDataSchemaIssue>();
            var issueCount = 0;
            var rows = new Dictionary<string, Dictionary<string, object?>>(StringComparer.Ordinal);
            int? rowCount = null;
            if (table.Key.Length == 0) Issue(null, null, "missingPrimaryKey", "The database table has no primary key.");
            if (!snapshot.Files.TryGetValue(table.Name, out var file))
                Issue(null, null, "missingFile", $"GitHub has no {table.Name}.json file.");
            else if (file.Error is not null)
                Issue(null, null, "invalidJson", file.Error);
            else if (file.Rows.ValueKind != JsonValueKind.Array)
                Issue(null, null, "expectedArray", "The JSON file must contain an array of table rows.");
            else
            {
                rowCount = file.Rows.GetArrayLength();
                var names = table.Columns.ToDictionary(column => column.Name, StringComparer.OrdinalIgnoreCase);
                var rowNumber = 0;
                foreach (var item in file.Rows.EnumerateArray())
                {
                    rowNumber++;
                    if (item.ValueKind != JsonValueKind.Object)
                    {
                        Issue(rowNumber, null, "expectedObject", "A table row must be an object.");
                        continue;
                    }
                    var before = issueCount;
                    var values = new Dictionary<string, object?>(StringComparer.Ordinal);
                    var supplied = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var property in item.EnumerateObject())
                    {
                        if (!supplied.Add(property.Name))
                            Issue(rowNumber, property.Name, "duplicateColumn", "The row contains the same column twice.");
                        else if (!names.TryGetValue(property.Name, out var column))
                            Issue(rowNumber, property.Name, "unknownColumn", "The database table has no such column.");
                        else if (TryNormalize(property.Value, column, out var value))
                            values.Add(column.Name, value);
                        else
                            Issue(rowNumber, column.Name, "invalidValue", $"Expected {column.SqlType}{(column.Nullable ? " or null" : "")}.");
                    }
                    foreach (var column in table.Columns.Where(column => !supplied.Contains(column.Name)))
                        Issue(rowNumber, column.Name, "missingColumn", "The row does not specify this column.");
                    if (issueCount == before && table.Key.Length != 0 && !rows.TryAdd(Key(table, values), values))
                        Issue(rowNumber, null, "duplicatePrimaryKey", "Another GitHub row has the same primary key.");
                }
            }
            if (issueCount == 0) tableRows.Add(table.Name, rows);
            reports.Add(new RailDataTableSchema(table.Name, rowCount, table.Key.Select(column => column.Name).ToArray(),
                issueCount == 0, issueCount, issues.ToArray()));
            continue;

            void Issue(int? row, string? column, string code, string message)
            {
                issueCount++;
                if (issues.Count < SchemaIssueLimit) issues.Add(new RailDataSchemaIssue(row, column, code, message));
            }
        }

        var knownTables = tables.Select(table => table.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var name in snapshot.Files.Keys.Where(name => !knownTables.Contains(name)).Order(StringComparer.Ordinal))
            reports.Add(new RailDataTableSchema(name, null, [], false, 1,
                [new RailDataSchemaIssue(null, null, "unknownTable", "The Metro schema has no corresponding table.")]));
        return (new RailDataSchemaReport(snapshot.Repository, snapshot.Commit, database, reports.Count != 0
            && reports.All(table => table.Compatible), reports.ToArray()), tableRows);
    }

    private static bool TryNormalize(JsonElement value, MetroColumn column, out object? normalized)
    {
        normalized = null;
        if (value.ValueKind == JsonValueKind.Null) return column.Nullable;
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        switch (column.Type)
        {
            case "bit":
                if (value.ValueKind is JsonValueKind.True or JsonValueKind.False)
                    normalized = value.GetBoolean();
                else if (text is "0" or "1")
                    normalized = text == "1";
                else if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var bit) && bit is 0 or 1)
                    normalized = bit == 1;
                return normalized is not null;
            case "tinyint" or "smallint" or "int" or "bigint":
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var number)) return false;
                var inRange = column.Type switch
                {
                    "tinyint" => number is >= byte.MinValue and <= byte.MaxValue,
                    "smallint" => number is >= short.MinValue and <= short.MaxValue,
                    "int" => number is >= int.MinValue and <= int.MaxValue,
                    _ => true
                };
                normalized = number;
                return inRange;
            case "decimal" or "numeric":
                if (value.ValueKind != JsonValueKind.Number || !value.TryGetDecimal(out var decimalValue)) return false;
                var rounded = decimal.Round(decimalValue, Math.Min((int)column.Scale, 28), MidpointRounding.AwayFromZero);
                normalized = decimalValue;
                return decimal.Truncate(rounded).ToString(CultureInfo.InvariantCulture).TrimStart('-', '0').Length
                    <= column.Precision - column.Scale;
            case "varchar" or "char" or "nvarchar" or "nchar":
                normalized = text;
                return text is not null && (column.Length < 0 || text.Length <=
                    (column.Type.StartsWith('n') ? column.Length / 2 : column.Length));
            case "time":
                if (text is null || !TimeOnly.TryParseExact(text, ["HH:mm:ss", "HH:mm:ss.FFFFFFF"],
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)) return false;
                normalized = time.ToString("O", CultureInfo.InvariantCulture);
                return true;
            default:
                return false;
        }
    }

    private static bool SameValue(MetroColumn column, object? github, object? database)
    {
        if (github is decimal source && database is decimal stored)
        {
            // RailData's coordinate exporter writes IEEE single-precision values as JSON numbers.
            // Recognize that exact serialization, while retaining edited decimal coordinates.
            return decimal.Round(source, Math.Min((int)column.Scale, 28), MidpointRounding.AwayFromZero) == stored
                || column.Name is "Latitude" or "Longitude"
                    && double.Parse(source.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) == (double)(float)stored;
        }
        if (github is string a && database is string b && column.Type is "char" or "nchar")
            return string.Equals(a.TrimEnd(' '), b.TrimEnd(' '), StringComparison.Ordinal);
        return Equals(github, database);
    }

    private static string Key(MetroTable table, Dictionary<string, object?> row) =>
        JsonSerializer.Serialize(table.Key.Select(column => row[column.Name]));

    private static string QuoteIdentifier(string name) => "[" + name.Replace("]", "]]", StringComparison.Ordinal) + "]";

    private sealed record MetroTable(string Name, MetroColumn[] Columns, MetroColumn[] Key);
    private sealed record MetroColumn(string Name, string Type, short Length, byte Precision, byte Scale, bool Nullable,
        int KeyOrdinal, bool IsIdentity)
    {
        public string SqlType => Type switch
        {
            "varchar" or "char" => $"{Type}({(Length < 0 ? "max" : Length.ToString(CultureInfo.InvariantCulture))})",
            "nvarchar" or "nchar" => $"{Type}({(Length < 0 ? "max" : (Length / 2).ToString(CultureInfo.InvariantCulture))})",
            "decimal" or "numeric" => $"{Type}({Precision},{Scale})",
            _ => Type
        };
    }
}

public sealed record RailDataSchemaIssue(int? Row, string? Column, string Code, string Message);
public sealed record RailDataTableSchema(string Table, int? GitHubRows, string[] PrimaryKey,
    bool Compatible, int IssueCount, RailDataSchemaIssue[] Issues);
public sealed record RailDataSchemaReport(string Repository, string Commit, string Database, bool Compatible, RailDataTableSchema[] Tables);
public sealed record RailDataTableDifference(string Table, int GitHubRows, int DatabaseRows,
    int OnlyInGitHub, int OnlyInDatabase, int Changed);
public sealed record RailDataColumnDifference(string Column, object? GitHubValue, object? DatabaseValue);
public sealed record RailDataRowDifference(string Table, string Kind, Dictionary<string, object?> PrimaryKey,
    Dictionary<string, object?>? GitHubRow, Dictionary<string, object?>? DatabaseRow, RailDataColumnDifference[] Columns);
public sealed record RailDataDifferenceReport(RailDataSchemaReport Schema, bool ComparisonComplete, string[] SkippedTables,
    RailDataTableDifference[] Tables, long TotalDifferences, int Offset, int Limit, bool HasMore, RailDataRowDifference[] Differences);
