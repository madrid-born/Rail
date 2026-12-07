using Microsoft.EntityFrameworkCore;

namespace Rail.Api.Models.Metro;

public sealed class StationRecord
{
    public int Id { get; set; }
    public required string NameFa { get; set; }
    public required string NameEn { get; set; }
    [Precision(10, 7)] public decimal Latitude { get; set; }
    [Precision(10, 7)] public decimal Longitude { get; set; }
}

public sealed class RouteRecord
{
    public int Id { get; set; }
    public byte LineId { get; set; }
    public string? BranchCode { get; set; }
}

public sealed class ServicePatternRecord
{
    public short Id { get; set; }
    public int RouteId { get; set; }
    public bool IsBranchService { get; set; }
    public int ToTerminalId { get; set; }
    public int DirectionStationId { get; set; }
    public bool IsExpress { get; set; }
}

[PrimaryKey(nameof(ScheduleGroupId), nameof(Sequence))]
public sealed class ScheduleGroupStop
{
    public short ScheduleGroupId { get; set; }
    public short Sequence { get; set; }
    public int StationId { get; set; }
}

public sealed class TripDeparture
{
    public long Id { get; set; }
    public short ScheduleGroupId { get; set; }
    public int DayTypeId { get; set; }
    public TimeOnly DepartureTime { get; set; }
    public byte DepartureDayOffset { get; set; }
}

[PrimaryKey(nameof(ScheduleGroupId), nameof(DayTypeId), nameof(FromStopSequence))]
public sealed class TimeDistance
{
    public short ScheduleGroupId { get; set; }
    public int DayTypeId { get; set; }
    public short FromStopSequence { get; set; }
    public int TravelSeconds { get; set; }
}

[PrimaryKey(nameof(ScheduleGroupId), nameof(DayTypeId), nameof(FromStopSequence), nameof(NextTripIsExpress))]
public sealed class TravelTimeRule
{
    public short ScheduleGroupId { get; set; }
    public int DayTypeId { get; set; }
    public short FromStopSequence { get; set; }
    public bool NextTripIsExpress { get; set; }
    public int ExtraSeconds { get; set; }
}

public sealed class RoutePrice
{
    public int Id { get; set; }
    public int RouteId { get; set; }
    public int Amount { get; set; }
}

public sealed class RouteTrainConfiguration
{
    public int Id { get; set; }
    public int RouteId { get; set; }
    public int DirectionStationId { get; set; }
    public short CarriageCount { get; set; }
    public short? DoorsPerCarriage { get; set; }
}

public sealed class BoardingPosition
{
    public int Id { get; set; }
    public int StationId { get; set; }
    public int TrainConfigurationId { get; set; }
    public int CarriageNumber { get; set; }
    public int DoorNumber { get; set; }
    public ICollection<BoardingPositionDestination> Destinations { get; } = [];
}

public sealed class BoardingPositionDestination
{
    public int Id { get; set; }
    public int BoardingPositionId { get; set; }
    public int? ToRouteTrainConfigurationId { get; set; }
    public bool? EscalatorIn { get; set; }
    public bool? EscalatorOut { get; set; }
    public bool Elavator { get; set; }
    public bool Stairs { get; set; }
}
