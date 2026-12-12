namespace Rail.Api.Models;

public enum FavoriteType
{
    Station = 1,
    Navigation = 2,
}

public sealed class Favorite
{
    public int Id { get; set; }
    public Guid UserId { get; set; }
    public FavoriteType FavoriteType { get; set; }
    public int? ItemId { get; set; }
    public string? DetailedJson { get; set; }
    public bool? Active { get; set; }
    public string? Title { get; set; }
    public DateTimeOffset? DateOfCreation { get; set; }
}
