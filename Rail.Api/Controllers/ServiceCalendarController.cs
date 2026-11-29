using Microsoft.AspNetCore.Mvc;
using Rail.Api.Models.Metro;
using Rail.Api.Services;

namespace Rail.Api.Controllers;

[ApiController]
[Route("api/service-calendar")]
public sealed class ServiceCalendarController(HolidayCalendar holidays, TimeProvider clock) : ControllerBase
{
    [HttpGet]
    public async Task<CalendarDayInfo> Day([FromQuery] DateOnly? date, CancellationToken cancellationToken)
    {
        var serviceDate = date ?? DateOnly.FromDateTime(TehranTime.Now(clock));
        try
        {
            var day = await holidays.GetDayAsync(serviceDate, cancellationToken);
            return new CalendarDayInfo(day.ServiceDate, day.DayTypeCode, day.IsHoliday);
        }
        catch (HolidayCalendarException)
        {
            return new CalendarDayInfo(serviceDate, ServiceDayType.DefaultCodeFor(serviceDate), null);
        }
    }
}

public sealed record CalendarDayInfo(DateOnly ServiceDate, string DayTypeCode, bool? IsOfficialHoliday);
