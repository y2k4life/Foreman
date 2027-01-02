using System.Collections.Generic;

namespace Foreman.Application.Domain.World;

public sealed class WorldResponse
{
    public string Note { get; set; } = "times in game months; only what the game's world map shows: no site on a hidden location, a site on an unexplored one once radar has scanned it, an enemy once it is known";

    public int? HomeId { get; set; }

    /// <summary>The world map's size in its own units (x to the right, y up), as the game's map window draws it.</summary>
    public int? MapWidth { get; set; }

    public int? MapHeight { get; set; }

    /// <summary>Routes between revealed locations.</summary>
    public List<WorldRoute> Routes { get; set; } = new List<WorldRoute>();

    public MainShipInfo? Ship { get; set; }

    public List<LocationInfo> Locations { get; set; } = new List<LocationInfo>();
}
