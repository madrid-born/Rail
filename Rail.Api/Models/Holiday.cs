namespace Rail.Api.Models;

public sealed class Holiday
{
    public int Id { get; set; }
    public DateOnly Date { get; set; }
    public DateTimeOffset LastAccessed { get; set; }
    public bool IsHoliday { get; set; }
}
