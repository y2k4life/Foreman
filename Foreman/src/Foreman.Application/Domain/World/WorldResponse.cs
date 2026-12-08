using System.Collections.Generic;

namespace Foreman.Application.Domain.World;

public sealed class WorldResponse
{
    public string Note { get; set; } = "times in game months; hidden locations only show what kind of site they hold";

    public int? HomeId { get; set; }

    public MainShipInfo? Ship { get; set; }

    public List<LocationInfo> Locations { get; set; } = new List<LocationInfo>();
}
