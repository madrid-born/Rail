using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Rail.Api.Services;

internal sealed class TimetableQueryInterceptor : DbCommandInterceptor
{
    public override InterceptionResult<DbDataReader> ReaderExecuting(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result)
    {
        LimitTimetableMemory(command);
        return result;
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command,
        CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        LimitTimetableMemory(command);
        return ValueTask.FromResult(result);
    }

    private static void LimitTimetableMemory(DbCommand command)
    {
        if (!command.CommandText.Contains("[Metro].[TimetableTrips]", StringComparison.Ordinal)
            && !command.CommandText.Contains("[Metro].[TimetableStops]", StringComparison.Ordinal))
            return;

        // Joins over the timetable's window functions can otherwise wait on an
        // oversized query memory grant, especially on SQL Server Express.
        command.CommandText = command.CommandText.TrimEnd().TrimEnd(';') +
            "\nOPTION (MAX_GRANT_PERCENT = 5, MAXDOP 1);";
    }
}
