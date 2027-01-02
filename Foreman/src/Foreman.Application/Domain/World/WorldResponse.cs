using System.Collections.Generic;

namespace Foreman.Application.Domain.World;

public sealed class WorldResponse
{
    public string Note { get; set; } = "times in game months; only what the game's world map shows: no site on a hidden location, a site on an unexplored one once radar has scanned it, an enemy once it is known";

    public int? HomeId { get; set; }

    public MainShipInfo? Ship { get; set; }

    public List<LocationInfo> Locations { get; set; } = new List<LocationInfo>();
}
