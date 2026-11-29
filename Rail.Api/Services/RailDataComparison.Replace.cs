using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;

namespace Rail.Api.Services;

public sealed partial class RailDataComparison
{
    public async Task<RailDataReplaceReport> ReplaceAsync(CancellationToken cancellationToken)
    {
        await using var connection = await ConnectAsync(cancellationToken);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        await LockReplacementAsync(connection, transaction, cancellationToken);
        var snapshot = await github.ReadAsync(cancellationToken);
        var tables = await ReadSchemaAsync(connection, transaction, cancellationToken);
        var prepared = Prepare(snapshot, connection.Database, tables);
        if (!prepared.Report.Compatible) return new RailDataReplaceReport(prepared.Report, false, 0, []);

        var (orderedTables, retainedTables) = await ReadReplacementOrderAsync(
            connection, transaction, tables, cancellationToken);
        var summaries = new List<RailDataReplacedTable>(tables.Length);
        var changed = false;
        foreach (var table in tables)
        {
            var current = await ReadRowsAsync(connection, transaction, table, cancellationToken, lockForReplace: true);
            var incoming = prepared.Rows[table.Name];
            changed |= !RowsMatch(table, incoming, current);
            summaries.Add(new RailDataReplacedTable(table.Name, current.Count, incoming.Count));
        }

        if (changed)
        {
            // Remove Metro dependants before parents. Keep externally referenced primary keys in place.
            foreach (var table in orderedTables.Reverse().Where(table => !retainedTables.Contains(table.Name)))
                await ExecuteAsync(connection, transaction, $"DELETE FROM {Qualified(table)};", cancellationToken);

            foreach (var table in orderedTables)
            {
                var incoming = prepared.Rows[table.Name].Values;
                if (retainedTables.Contains(table.Name))
                    await ReplaceReferencedTableAsync(connection, transaction, table, incoming, cancellationToken);
                else
                    await CopyRowsAsync(connection, transaction, table, Qualified(table), incoming, cancellationToken);
            }

            foreach (var table in tables)
            {
                var actual = await ReadRowsAsync(connection, transaction, table, cancellationToken);
                if (!RowsMatch(table, prepared.Rows[table.Name], actual))
                    throw new RailDataImportConflictException("The written Metro data did not match the GitHub snapshot.");
            }
        }

        await transaction.CommitAsync(cancellationToken);
        return new RailDataReplaceReport(prepared.Report, changed, summaries.Sum(table => (long)table.GitHubRows),
            summaries.ToArray());
    }

    private static async Task LockReplacementAsync(SqlConnection connection, SqlTransaction transaction,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand("""
            DECLARE @result int;
            EXEC @result = sys.sp_getapplock @Resource = N'RailData.Metro.Replace',
                @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 10000;
            SELECT @result;
            """, connection, transaction);
        if (await command.ExecuteScalarAsync(cancellationToken) is not int result || result < 0)
            throw new RailDataImportConflictException("Another Metro replacement is in progress. Try again shortly.");
    }

    private static async Task<(MetroTable[] Order, HashSet<string> Retained)> ReadReplacementOrderAsync(
        SqlConnection connection, SqlTransaction transaction, MetroTable[] tables, CancellationToken cancellationToken)
    {
        var tableNames = tables.Select(table => table.Name).ToHashSet(StringComparer.Ordinal);
        var parents = tables.ToDictionary(table => table.Name, _ => new HashSet<string>(StringComparer.Ordinal),
            StringComparer.Ordinal);
        var retain = new HashSet<string>(StringComparer.Ordinal);
        await using var command = new SqlCommand("""
            SELECT OBJECT_SCHEMA_NAME(fk.parent_object_id), OBJECT_NAME(fk.parent_object_id),
                OBJECT_SCHEMA_NAME(fk.referenced_object_id), OBJECT_NAME(fk.referenced_object_id),
                fk.delete_referential_action, fk.update_referential_action, fk.is_disabled, fk.is_not_trusted,
                ISNULL(idx.is_primary_key, 0)
            FROM sys.foreign_keys fk
            LEFT JOIN sys.indexes idx ON idx.object_id = fk.referenced_object_id AND idx.index_id = fk.key_index_id
            WHERE OBJECT_SCHEMA_NAME(fk.parent_object_id) = N'Metro'
               OR OBJECT_SCHEMA_NAME(fk.referenced_object_id) = N'Metro';
            """, connection, transaction);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var sourceIsMetro = reader.GetString(0) == "Metro";
            var targetIsMetro = reader.GetString(2) == "Metro";
            var target = reader.GetString(3);
            if (reader.GetBoolean(6) || reader.GetBoolean(7))
                throw new RailDataImportConflictException("A Metro foreign key is disabled or untrusted.");
            if (sourceIsMetro && targetIsMetro)
            {
                parents[reader.GetString(1)].Add(target);
            }
            else if (!sourceIsMetro)
            {
                if (reader.GetByte(4) != 0 || reader.GetByte(5) != 0 || !reader.GetBoolean(8))
                    throw new RailDataImportConflictException("An external reference cannot be preserved safely.");
                retain.Add(target);
            }
        }
        if (retain.Any(table => parents[table].Count != 0))
            throw new RailDataImportConflictException("An externally referenced table depends on another Metro table.");

        var order = new List<MetroTable>(tables.Length);
        var resolved = new HashSet<string>(StringComparer.Ordinal);
        while (resolved.Count < tableNames.Count)
        {
            var next = tables.Where(table => !resolved.Contains(table.Name) && parents[table.Name].IsSubsetOf(resolved)).ToArray();
            if (next.Length == 0)
                throw new RailDataImportConflictException("The Metro schema has a circular foreign-key dependency.");
            order.AddRange(next);
            resolved.UnionWith(next.Select(table => table.Name));
        }
        return (order.ToArray(), retain);
    }

    private static async Task ReplaceReferencedTableAsync(SqlConnection connection, SqlTransaction transaction,
        MetroTable table, IEnumerable<Dictionary<string, object?>> rows, CancellationToken cancellationToken)
    {
        const string stage = "#RailDataReplacement";
        var target = Qualified(table);
        var columns = string.Join(", ", table.Columns.Select(column => QuoteIdentifier(column.Name)));
        var targetColumns = string.Join(", ", table.Columns.Select(column => $"target.{QuoteIdentifier(column.Name)}"));
        var matches = string.Join(" AND ", table.Key.Select(column =>
            $"target.{QuoteIdentifier(column.Name)} = incoming.{QuoteIdentifier(column.Name)}"));
        var exists = $"EXISTS (SELECT 1 FROM {stage} AS incoming WHERE {matches})";
        // The join prevents SELECT INTO from copying the identity property to the staging table.
        await ExecuteAsync(connection, transaction,
            $"SELECT TOP (0) {targetColumns} INTO {stage} FROM {target} AS target CROSS JOIN (SELECT 1 AS Seed) AS EmptyStage;",
            cancellationToken);
        await CopyRowsAsync(connection, transaction, table, stage, rows, cancellationToken);
        await ExecuteAsync(connection, transaction,
            $"DELETE target FROM {target} AS target WHERE NOT {exists};", cancellationToken);

        var setters = table.Columns.Where(column => column.KeyOrdinal == 0 && !column.IsIdentity)
            .Select(column => $"{QuoteIdentifier(column.Name)} = incoming.{QuoteIdentifier(column.Name)}").ToArray();
        if (setters.Length != 0)
            await ExecuteAsync(connection, transaction, $"""
                UPDATE target SET {string.Join(", ", setters)}
                FROM {target} AS target JOIN {stage} AS incoming ON {matches};
                """, cancellationToken);

        var insert = $"""
            INSERT INTO {target} ({columns})
            SELECT {columns} FROM {stage} AS incoming
            WHERE NOT EXISTS (SELECT 1 FROM {target} AS target WHERE {matches});
            """;
        if (table.Columns.Any(column => column.IsIdentity))
            insert = $"SET IDENTITY_INSERT {target} ON; {insert} SET IDENTITY_INSERT {target} OFF;";
        await ExecuteAsync(connection, transaction, insert, cancellationToken);
        await ExecuteAsync(connection, transaction, $"DROP TABLE {stage};", cancellationToken);
    }

    private static async Task CopyRowsAsync(SqlConnection connection, SqlTransaction transaction, MetroTable table,
        string destination, IEnumerable<Dictionary<string, object?>> incoming, CancellationToken cancellationToken)
    {
        using var data = new DataTable { Locale = CultureInfo.InvariantCulture };
        foreach (var column in table.Columns)
        {
            var type = column.Type switch
            {
                "bit" => typeof(bool),
                "tinyint" => typeof(byte),
                "smallint" => typeof(short),
                "int" => typeof(int),
                "bigint" => typeof(long),
                "decimal" or "numeric" => typeof(decimal),
                "time" => typeof(TimeSpan),
                _ => typeof(string)
            };
            data.Columns.Add(column.Name, type);
        }
        foreach (var row in incoming)
            data.Rows.Add(table.Columns.Select(column =>
            {
                var value = row[column.Name];
                if (value is null) return DBNull.Value;
                if (column.Type == "time")
                    return TimeOnly.ParseExact((string)value, "O", CultureInfo.InvariantCulture).ToTimeSpan();
                if (value is decimal number)
                    return decimal.Round(number, Math.Min((int)column.Scale, 28), MidpointRounding.AwayFromZero);
                return Convert.ChangeType(value, data.Columns[column.Name]!.DataType, CultureInfo.InvariantCulture);
            }).ToArray());
        if (data.Rows.Count == 0) return;

        using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.KeepIdentity | SqlBulkCopyOptions.KeepNulls
            | SqlBulkCopyOptions.CheckConstraints | SqlBulkCopyOptions.FireTriggers, transaction)
        {
            DestinationTableName = destination
        };
        foreach (var column in table.Columns) bulk.ColumnMappings.Add(column.Name, column.Name);
        await bulk.WriteToServerAsync(data, cancellationToken);
    }

    private static async Task ExecuteAsync(SqlConnection connection, SqlTransaction transaction, string sql,
        CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static bool RowsMatch(MetroTable table, Dictionary<string, Dictionary<string, object?>> expected,
        Dictionary<string, Dictionary<string, object?>> actual) =>
        expected.Count == actual.Count && expected.All(row => actual.TryGetValue(row.Key, out var stored)
            && table.Columns.All(column => SameValue(column, row.Value[column.Name], stored[column.Name])));

    private static string Qualified(MetroTable table) => "[Metro]." + QuoteIdentifier(table.Name);
}

public sealed record RailDataReplacedTable(string Table, int PreviousRows, int GitHubRows);
public sealed record RailDataReplaceReport(RailDataSchemaReport Schema, bool Changed, long TotalRows,
    RailDataReplacedTable[] Tables);
public sealed class RailDataImportConflictException(string message) : Exception(message);
