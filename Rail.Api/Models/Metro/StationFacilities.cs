using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Rail.Api.Models.Metro;

public enum AmenityType : byte
{
    Restroom = 1,
    Elevator = 2,
    Atm = 3,
    CoffeeShop = 4,
    FastFood = 5,
    GroceryStore = 6,
    FreeWifi = 7,
    PrayerRoom = 8,
    Parking = 9,
    Police = 10
}

[PrimaryKey(nameof(StationId))]
public sealed class StationAmenity
{
    public required string StationId { get; set; }
    public bool? HasRestroom { get; set; }
    public bool? HasElevator { get; set; }
    public bool? HasAtm { get; set; }
    public bool? HasCoffeeShop { get; set; }
    public bool? HasFastFood { get; set; }
    public bool? HasGroceryStore { get; set; }
    public bool? HasFreeWifi { get; set; }
    public bool? HasPrayerRoom { get; set; }
    public bool? HasParking { get; set; }
    public bool? HasPolice { get; set; }
    public Station Station { get; set; } = null!;
}

public sealed class StationEntrance
{
    public int Id { get; set; }
    public required string StationId { get; set; }
    [MaxLength(50)] public required string Code { get; set; }
    [Precision(10, 7)] public decimal? Latitude { get; set; }
    [Precision(10, 7)] public decimal? Longitude { get; set; }
    public bool? EscalatorUp { get; set; }
    public bool? EscalatorDown { get; set; }
    public bool Elavator { get; set; }
    public bool Stairs { get; set; }
    public Station Station { get; set; } = null!;
}
