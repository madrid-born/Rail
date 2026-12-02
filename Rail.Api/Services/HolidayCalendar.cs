using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Rail.Api.Models;
using Rail.Api.Models.Metro;

namespace Rail.Api.Services;

public sealed class HolidayCalendar(HttpClient client, AppDbContext db, TimeProvider clock)
{
    private static readonly TimeSpan CacheLifetime = TimeSpan.FromHours(24);

    public async Task<TimeTableServiceDay> GetDayAsync(DateOnly date, CancellationToken cancellationToken) =>
        DescribeDay(date, (await ReadHolidayAsync(date, cancellationToken)).IsHoliday);

    internal async Task<TimeTableServiceDay> GetCachedDayAsync(DateOnly date, IMemoryCache cache,
        CancellationToken cancellationToken)
    {
        var key = (typeof(CachedHoliday), date);
        if (!cache.TryGetValue<CachedHoliday>(key, out var decision)
            || clock.GetUtcNow() - decision.LastAccessed >= CacheLifetime)
        {
            var holiday = await ReadHolidayAsync(date, cancellationToken);
            decision = new CachedHoliday(holiday.IsHoliday, holiday.LastAccessed);
            cache.Set(key, decision, TimeSpan.FromMinutes(1));
        }

        return DescribeDay(date, decision.IsHoliday);
    }

    private async Task<Holiday> ReadHolidayAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var holiday = await db.Holidays.AsTracking().SingleOrDefaultAsync(h => h.Date == date, cancellationToken);
        if (holiday is null || clock.GetUtcNow() - holiday.LastAccessed >= CacheLifetime)
        {
            var isHoliday = await FetchHolidayAsync(date, cancellationToken);
            if (holiday is null)
            {
                holiday = new Holiday { Date = date };
                db.Holidays.Add(holiday);
            }

            holiday.IsHoliday = isHoliday;
            holiday.LastAccessed = clock.GetUtcNow();
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException exception) when (exception.Entries.Count == 1
                && ReferenceEquals(exception.Entries[0].Entity, holiday)
                && (exception is DbUpdateConcurrencyException
                    || exception.InnerException is SqlException { Number: 2601 or 2627 }))
            {
                // Another request refreshed this date first. Use the row it saved.
                db.Entry(holiday).State = EntityState.Detached;
                holiday = await db.Holidays.AsNoTracking().SingleAsync(h => h.Date == date, cancellationToken);
            }
        }

        return holiday;
    }

    private static TimeTableServiceDay DescribeDay(DateOnly date, bool isHoliday) =>
        new(date, date.DayOfWeek.ToString(), isHoliday,
            isHoliday ? ServiceDayType.FridayOrHoliday : ServiceDayType.DefaultCodeFor(date));

    private async Task<bool> FetchHolidayAsync(DateOnly date, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.GetFromJsonAsync<HolidayResponse>(
                $"gregorian/{date.Year}/{date.Month}/{date.Day}", cancellationToken);
            if (response?.IsHoliday == null) throw new JsonException("Missing is_holiday flag.");
            return response.IsHoliday.Value;
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || exception is OperationCanceledException && !cancellationToken.IsCancellationRequested)
        {
            throw new HolidayCalendarException("The holiday service could not verify the requested service date.", exception);
        }
    }

    private sealed record HolidayResponse([property: JsonPropertyName("is_holiday")] bool? IsHoliday);
    private readonly record struct CachedHoliday(bool IsHoliday, DateTimeOffset LastAccessed);
}

public sealed class HolidayCalendarException(string message, Exception innerException) : Exception(message, innerException);
public sealed record TimeTableServiceDay(DateOnly ServiceDate, string DayOfWeek, bool IsHoliday, string DayTypeCode);
