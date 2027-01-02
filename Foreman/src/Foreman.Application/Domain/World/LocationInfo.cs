namespace Foreman.Application.Domain.World;

public sealed class LocationInfo
{
    public int Id { get; set; }

    public string? Name { get; set; }

    public string State { get; set; } = "";

    /// <summary>Where the game's map draws it (x to the right, y up); left out while hidden.</summary>
    public int? X { get; set; }

    public int? Y { get; set; }

    public SiteInfo? Site { get; set; }

    public EnemyInfo? Enemy { get; set; }

    public bool? HasLoot { get; set; }

    public TripInfo? RoundTrip { get; set; }
}
