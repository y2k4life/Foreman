using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Layout;
using Foreman.Application.Domain.Terrain;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Land, sea and ore around the base from the Foreman terrain route. Groups land cells into islands, finds the
/// home island (the one with most buildings), totals each island's ore within mining depth, and for every other island
/// finds the cheapest sea crossing from home: the path through the fewest and shallowest sea cells, with its length,
/// depth and the fill a causeway would need.
/// </summary>
[McpServerToolType]
public static class TerrainTools
{
    /// <summary>Causeway width in tiles and height above the sea surface, for the fill estimate.</summary>
    private const int CausewayWidth = 4;
    private const double CausewayAboveSea = 2;

    private static readonly LiveClient s_client = new LiveClient();

    /// <summary>Products that are fill or dirt, not ore: left out of the ore totals.</summary>
    private static readonly HashSet<string> s_notOre = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "Product_Rock", "Product_Dirt", "Product_Sand", "Product_Gravel", "Product_Slag", "Product_SlagCrushed",
    };

    [McpServerTool(Name = "live_terrain"), Description(
        "Land, sea and ore around the base in the running game, to decide where to bridge or build a causeway to another " +
        "island. Groups the map into islands, finds the home island (most buildings), and lists each island's ore within " +
        "mining depth (iron ore, copper ore, limestone, coal, quartz, ...) with the cheapest sea crossing from home: " +
        "sea tiles to cross, water depth, start and end coordinates, and the fill a 4-wide causeway would need. Also " +
        "what ore is left on the home island and how much of it lies inside mine tower areas. 'product' ranks islands by " +
        "one product. Coordinates match live_layout. Needs the Foreman mod with the terrain route.")]
    public static async Task<string> LiveTerrain(
        [Description("Optional: rank by this product, e.g. 'iron', 'copper', 'limestone', 'Product_Coal'")] string? product = null,
        [Description("Cell size in tiles (8-128, default 32): smaller is finer but slower")] int cell = 32,
        [Description("Depth below the surface to count ore, in tiles (default 20)")] int depth = 20,
        [Description("How many islands to list (default 8)")] int top = 8)
    {
        TerrainResponse terrain;
        try
        {
            terrain = await s_client.GetAsync<TerrainResponse>($"/api/v1/mod/foreman/terrain?cell={cell}&depth={depth}");
        }
        catch (LiveException ex)
        {
            return "The terrain route is not available: rebuild and enable the Foreman mod (it needs /api/v1/mod/foreman/terrain), "
                + $"then restart the game. ({ex.Message})";
        }

        // Without the layout the home island falls back to the mine towers.
        LayoutResponse? layout = await s_client.TryGetAsync<LayoutResponse>("/api/v1/mod/foreman/layout");
        TerrainMap map = Build(terrain, layout);
        return Report(map, terrain, product, Math.Max(1, top));
    }

    private static TerrainMap Build(TerrainResponse terrain, LayoutResponse? layout)
    {
        int cellSize = terrain.Cell;
        var cells = new Dictionary<(int X, int Y), TerrainCell>();
        foreach (CellInfo info in terrain.Cells)
        {
            cells[(info.Cx, info.Cy)] = new TerrainCell(info);
        }

        // Buildings per cell: from the layout's buildings, else the mine towers.
        var points = (layout?.Buildings ?? []).Select(building => ((building.MinX + building.MaxX) / 2, (building.MinY + building.MaxY) / 2)).ToList();
        if (points.Count == 0)
        {
            points = terrain.MineTowers.Select(tower => (tower.X, tower.Y)).ToList();
        }

        foreach (var (x, y) in points)
        {
            if (cells.TryGetValue((x / cellSize, y / cellSize), out TerrainCell? cell))
            {
                cell.Buildings++;
            }
        }

        // Islands: 4-connected land cells.
        var islands = new List<Island>();
        foreach (TerrainCell start in cells.Values.Where(cell => cell.IsLand && cell.Island < 0))
        {
            var island = new Island { Id = islands.Count };
            var queue = new Queue<TerrainCell>([start]);
            start.Island = island.Id;
            while (queue.Count > 0)
            {
                TerrainCell cell = queue.Dequeue();
                island.Cells.Add(cell);
                foreach (TerrainCell neighbour in Neighbours(cells, cell).Where(neighbour => neighbour.IsLand && neighbour.Island < 0))
                {
                    neighbour.Island = island.Id;
                    queue.Enqueue(neighbour);
                }
            }

            island.Buildings = island.Cells.Sum(cell => cell.Buildings);
            foreach (TerrainCell cell in island.Cells)
            {
                foreach (var (material, quantity) in cell.Quantity)
                {
                    island.Ore[material] = island.Ore.GetValueOrDefault(material) + quantity;
                }
            }

            islands.Add(island);
        }

        Island? home = islands.Where(island => island.Buildings > 0).OrderByDescending(island => island.Buildings).FirstOrDefault();
        return new TerrainMap
        {
            CellSize = cellSize,
            Islands = islands,
            Home = home,
            Crossings = home == null ? [] : Crossings(cells, home, cellSize),
        };
    }

    private static IEnumerable<TerrainCell> Neighbours(Dictionary<(int X, int Y), TerrainCell> cells, TerrainCell cell)
    {
        foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
        {
            if (cells.TryGetValue((cell.Cx + dx, cell.Cy + dy), out TerrainCell? neighbour))
            {
                yield return neighbour;
            }
        }
    }

    /// <summary>
    /// Dijkstra from the home island through sea cells: a sea cell costs its fill (cell width × causeway width × depth
    /// plus height above sea, scaled by its sea share); a land cell of another island ends the path there.
    /// </summary>
    private static Dictionary<int, Crossing> Crossings(Dictionary<(int X, int Y), TerrainCell> cells, Island home, int cellSize)
    {
        var distance = new Dictionary<TerrainCell, double>();
        var previous = new Dictionary<TerrainCell, TerrainCell>();
        var queue = new PriorityQueue<TerrainCell, double>();
        foreach (TerrainCell cell in home.Cells)
        {
            distance[cell] = 0;
            queue.Enqueue(cell, 0);
        }

        var result = new Dictionary<int, Crossing>();
        while (queue.TryDequeue(out TerrainCell? cell, out double fill))
        {
            if (fill > distance[cell])
            {
                continue;
            }

            if (cell.IsLand && cell.Island != home.Id)
            {
                // Don't path across other islands: each crossing is home → that island.
                result.TryAdd(cell.Island, Describe(cell, previous, home, cellSize, fill));
                continue;
            }

            foreach (TerrainCell neighbour in Neighbours(cells, cell))
            {
                if (neighbour.IsLand && neighbour.Island == home.Id)
                {
                    continue;
                }

                double next = fill + Cost(neighbour);
                if (next < distance.GetValueOrDefault(neighbour, double.MaxValue))
                {
                    distance[neighbour] = next;
                    previous[neighbour] = cell;
                    queue.Enqueue(neighbour, next);
                }
            }
        }

        return result;

        double Cost(TerrainCell cell) => cell.IsLand ? 0 : cellSize * CausewayWidth * cell.SeaShare * (cell.SeaDepthAvg + CausewayAboveSea);
    }

    private static Crossing Describe(TerrainCell end, Dictionary<TerrainCell, TerrainCell> previous, Island home, int cellSize, double fill)
    {
        var sea = new List<TerrainCell>();
        TerrainCell cell = end;
        TerrainCell from = end;
        while (previous.TryGetValue(cell, out TerrainCell? before))
        {
            if (before.IsLand && before.Island == home.Id)
            {
                from = before;
                break;
            }

            sea.Add(before);
            cell = before;
        }

        return new Crossing
        {
            SeaCells = sea.Count,
            LengthTiles = sea.Sum(seaCell => seaCell.SeaShare) * cellSize,
            DepthAvg = sea.Count == 0 ? 0 : sea.Average(seaCell => seaCell.SeaDepthAvg),
            DepthMax = sea.Count == 0 ? 0 : sea.Max(seaCell => seaCell.SeaDepthMax),
            FillTiles = fill,
            From = (from.CenterX, from.CenterY),
            To = (end.CenterX, end.CenterY),
        };
    }

    private static string Report(TerrainMap map, TerrainResponse terrain, string? product, int top)
    {
        var text = new StringBuilder();
        text.AppendLine($"TERRAIN: map {terrain.Width} x {terrain.Height} tiles, cells of {map.CellSize} tiles, "
            + $"ore counted {terrain.Depth} tiles deep (product units a mine would get). Sea surface is height 0.");
        if (map.Home is not { } home)
        {
            return text.AppendLine("No buildings found to tell which island is home.").ToString();
        }

        var ores = terrain.Materials.Where(material => !string.IsNullOrEmpty(material.Product) && !s_notOre.Contains(material.Product)).ToList();
        MaterialInfo? focus = null;
        if (!string.IsNullOrWhiteSpace(product))
        {
            string wanted = product.Trim();
            focus = ores.FirstOrDefault(material => material.Product!.Equals(wanted, StringComparison.OrdinalIgnoreCase)
                    || material.Product.Equals("Product_" + wanted, StringComparison.OrdinalIgnoreCase))
                ?? ores.FirstOrDefault(material => OreName(material).Contains(wanted, StringComparison.OrdinalIgnoreCase)
                    || material.Product!.Contains(wanted, StringComparison.OrdinalIgnoreCase));
            if (focus == null)
            {
                text.AppendLine($"No ore matches '{product}'. Ores on this map: {string.Join(", ", ores.Select(OreName).Distinct())}.");
            }
        }

        var (homeX, homeY) = home.Center;
        text.AppendLine($"HOME ISLAND: {Fmt(home.LandTiles)} land tiles around ({homeX}, {homeY}), {home.Buildings} buildings.");
        text.AppendLine($"  ore: {OreList(home.Ore)}");
        if (terrain.MineTowers.Count > 0)
        {
            var inTowers = new Dictionary<int, double>();
            foreach (TerrainCell cell in home.Cells.Where(cell => terrain.MineTowers.Any(tower => cell.CenterX >= tower.MinX && cell.CenterX <= tower.MaxX
                && cell.CenterY >= tower.MinY && cell.CenterY <= tower.MaxY)))
            {
                foreach (var (material, quantity) in cell.Quantity)
                {
                    inTowers[material] = inTowers.GetValueOrDefault(material) + quantity;
                }
            }

            text.AppendLine($"  inside your {terrain.MineTowers.Count} mine tower areas (by cell, rough): {OreList(inTowers)}");
        }

        var others = map.Islands.Where(island => island.Id != home.Id && island.Cells.Count >= 2 && map.Crossings.ContainsKey(island.Id)).ToList();
        var ranked = focus != null
            ? others.Where(island => Focus(island.Ore) >= 1).OrderByDescending(island => Focus(island.Ore) / (1 + map.Crossings[island.Id].FillTiles / 1000)).ToList()
            : others.OrderByDescending(island => ores.Sum(material => island.Ore.GetValueOrDefault(material.Index)) / (1 + map.Crossings[island.Id].FillTiles / 1000)).ToList();
        text.AppendLine();
        text.AppendLine(focus != null
            ? $"ISLANDS WITH {OreName(focus).ToUpperInvariant()} ({ranked.Count}), best value for the crossing first:"
            : $"OTHER ISLANDS ({others.Count}), most ore for the crossing first:");
        foreach (Island island in ranked.Take(top))
        {
            Crossing crossing = map.Crossings[island.Id];
            var (islandX, islandY) = island.Center;
            text.AppendLine($"  Island at ({islandX}, {islandY}): {Fmt(island.LandTiles)} land tiles, {Fmt(Distance(home.Center, island.Center))} tiles from your base center"
                + (focus != null ? $"; {OreName(focus)} {Big(Focus(island.Ore))}" : ""));
            text.AppendLine($"    ore: {OreList(island.Ore)}");
            text.AppendLine(crossing.SeaCells == 0
                ? $"    crossing: none needed, it touches your island at ({crossing.To.X}, {crossing.To.Y}) at this cell size"
                : $"    crossing: ~{Fmt(Math.Round(crossing.LengthTiles))} tiles of sea from ({crossing.From.X}, {crossing.From.Y}) to ({crossing.To.X}, {crossing.To.Y}), "
                    + $"depth avg {Fmt(Math.Round(crossing.DepthAvg, 1))}, max {Fmt(Math.Round(crossing.DepthMax, 1))}; "
                    + $"{CausewayWidth}-wide causeway ~{Big(crossing.FillTiles)} tiles³ of fill");
        }

        if (ranked.Count == 0)
        {
            text.AppendLine(focus != null ? $"  No other island has {OreName(focus)} within {terrain.Depth} tiles." : "  None found.");
        }

        text.AppendLine();
        text.AppendLine($"Notes: islands are groups of {map.CellSize}-tile cells that are mostly land, so a narrow channel or spit can be "
            + "missed; use a smaller 'cell' for detail. Fill assumes a causeway raised "
            + $"{Fmt(CausewayAboveSea)} tiles above the sea; belts and pipes on pillars need no fill.");
        return text.ToString();

        string OreList(Dictionary<int, double> ore)
        {
            var list = ores.Where(material => ore.GetValueOrDefault(material.Index) >= 1)
                .GroupBy(OreName)
                .Select(group => (Name: group.Key, Quantity: group.Sum(material => ore.GetValueOrDefault(material.Index))))
                .OrderByDescending(entry => entry.Quantity)
                .Take(8)
                .ToList();
            return list.Count == 0 ? "no ore" : string.Join(", ", list.Select(entry => $"{entry.Name} {Big(entry.Quantity)}"));
        }

        double Focus(Dictionary<int, double> ore) => focus == null ? 0
            : ores.Where(material => OreName(material) == OreName(focus)).Sum(material => ore.GetValueOrDefault(material.Index));
    }

    /// <summary>The ore's product name, else the material's own name.</summary>
    private static string OreName(MaterialInfo material) => !string.IsNullOrEmpty(material.ProductName) ? material.ProductName : material.Name;

    private static double Distance((int X, int Y) from, (int X, int Y) to) => Math.Round(Math.Sqrt(Math.Pow(from.X - to.X, 2) + Math.Pow(from.Y - to.Y, 2)));

    private static string Big(double value) => value >= 1_000_000 ? $"{Fmt(Math.Round(value / 1_000_000, 1))}M"
        : value >= 10_000 ? $"{Fmt(Math.Round(value / 1000))}k"
        : Fmt(Math.Round(value));

    /// <summary>One cell of the terrain grid, with the island it belongs to and the buildings on it.</summary>
    private sealed class TerrainCell(CellInfo info)
    {
        public int Cx => info.Cx;

        public int Cy => info.Cy;

        public int Land => info.Land;

        public int Sea => info.Sea;

        public double SeaDepthAvg => info.SeaDepthAvg ?? 0;

        public double SeaDepthMax => info.SeaDepthMax ?? 0;

        /// <summary>Ore quantity by material index.</summary>
        public Dictionary<int, double> Quantity => info.Quantity ?? [];

        public int Island { get; set; } = -1;

        public int Buildings { get; set; }

        public bool IsLand => Land >= Sea;

        public int CenterX => (info.X0 + info.X1) / 2;

        public int CenterY => (info.Y0 + info.Y1) / 2;

        public double SeaShare => Land + Sea == 0 ? 0 : (double)Sea / (Land + Sea);
    }

    private sealed class Island
    {
        public int Id { get; init; }

        public List<TerrainCell> Cells { get; } = [];

        public int Buildings { get; set; }

        /// <summary>Ore quantity by material index.</summary>
        public Dictionary<int, double> Ore { get; } = [];

        public int LandTiles => Cells.Sum(cell => cell.Land);

        public (int X, int Y) Center => ((int)Cells.Average(cell => cell.CenterX), (int)Cells.Average(cell => cell.CenterY));
    }

    /// <summary>The cheapest sea crossing from the home island to another island.</summary>
    private sealed class Crossing
    {
        public int SeaCells { get; init; }

        public double LengthTiles { get; init; }

        public double DepthAvg { get; init; }

        public double DepthMax { get; init; }

        /// <summary>Fill a causeway needs, in tiles³.</summary>
        public double FillTiles { get; init; }

        public (int X, int Y) From { get; init; }

        public (int X, int Y) To { get; init; }
    }

    private sealed class TerrainMap
    {
        public int CellSize { get; init; }

        public List<Island> Islands { get; init; } = [];

        public Island? Home { get; init; }

        public Dictionary<int, Crossing> Crossings { get; init; } = [];
    }
}
