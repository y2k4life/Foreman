namespace Foreman.Application.Domain.World;

public sealed class LocationInfo
{
    public int Id { get; set; }

    public string? Name { get; set; }

    public string State { get; set; } = "";

    public SiteInfo? Site { get; set; }

    public EnemyInfo? Enemy { get; set; }

    public bool? HasLoot { get; set; }

    public TripInfo? RoundTrip { get; set; }
}
