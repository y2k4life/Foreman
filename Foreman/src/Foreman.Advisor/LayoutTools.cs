using System.ComponentModel;
using System.Text;
using Foreman.Application.Domain.Layout;
using ModelContextProtocol.Server;
using static Foreman.Advisor.Planner;

namespace Foreman.Advisor;

/// <summary>
/// Map positions from the Foreman layout route: where buildings stand, their footprint, rotation and recipes,
/// and the path of every belt, pipe and molten channel. Used to judge how a base is laid out and to plan where new
/// rows of buildings fit.
/// </summary>
[McpServerToolType]
public static class LayoutTools
{
    private static readonly LiveClient s_client = new LiveClient();

    [McpServerTool(Name = "live_layout"), Description(
        "Map layout of the running game: each building's footprint as tile bounds (x from..to, y from..to), height z, " +
        "rotation and recipes, and each belt, pipe and molten channel as its length and pivot points. Give an area " +
        "(minX, minY, maxX, maxY) or a building id with a radius to look at one part of the base; with neither, lists " +
        "machines and storages only, with the map extent and a count of transports. Ids match live_buildings and the " +
        "network. Needs the Foreman mod with the layout route.")]
    public static async Task<string> LiveLayout(
        [Description("Building id to center on, e.g. 559")] int? aroundId = null,
        [Description("Tiles around aroundId (default 40)")] int radius = 40,
        [Description("Area: smallest x tile")] int? minX = null,
        [Description("Area: smallest y tile")] int? minY = null,
        [Description("Area: largest x tile")] int? maxX = null,
        [Description("Area: largest y tile")] int? maxY = null)
    {
        LayoutResponse layout;
        try
        {
            layout = await s_client.GetAsync<LayoutResponse>("/api/v1/mod/foreman/layout");
        }
        catch (LiveException ex)
        {
            return "The layout route is not available: rebuild and enable the Foreman mod (it needs /api/v1/mod/foreman/layout), "
                + $"then restart the game. ({ex.Message})";
        }

        List<BuildingInfo> buildings = layout.Buildings;
        List<TransportInfo> transports = layout.Transports;
        if (aroundId is int id)
        {
            BuildingInfo? center = buildings.FirstOrDefault(building => building.Id == id);
            if (center == null)
            {
                return $"No building with id {id} on the map.";
            }

            minX = center.MinX - radius;
            maxX = center.MaxX + radius;
            minY = center.MinY - radius;
            maxY = center.MaxY + radius;
        }

        bool area = minX.HasValue || minY.HasValue || maxX.HasValue || maxY.HasValue;
        int areaMinX = minX ?? int.MinValue;
        int areaMinY = minY ?? int.MinValue;
        int areaMaxX = maxX ?? int.MaxValue;
        int areaMaxY = maxY ?? int.MaxValue;

        var text = new StringBuilder();
        text.AppendLine("Tiles: x grows east, y grows north, z is height. Footprints are inclusive tile bounds.");
        if (!area && buildings.Count > 0)
        {
            text.AppendLine($"Base extent: x {buildings.Min(building => building.MinX)}..{buildings.Max(building => building.MaxX)}, "
                + $"y {buildings.Min(building => building.MinY)}..{buildings.Max(building => building.MaxY)}; "
                + $"{buildings.Count} buildings, {transports.Count} belts/pipes/channels "
                + $"({Fmt(transports.Sum(transport => transport.Length))} tiles). Give an area or aroundId to see belts and all buildings.");
        }

        var shown = buildings
            .Where(building => Touches(building.MinX, building.MinY, building.MaxX, building.MaxY))
            .Where(building => area || building.Kind is "machine" or "storage")
            .OrderBy(building => building.MinY)
            .ThenBy(building => building.MinX)
            .ToList();
        text.AppendLine($"BUILDINGS ({shown.Count}):");
        foreach (BuildingInfo building in shown)
        {
            text.AppendLine(BuildingLine(building));
        }

        if (area)
        {
            var belts = transports
                .Where(transport => transport.Pivots.Count > 0 && Touches(
                    transport.Pivots.Min(pivot => Coordinate(pivot, 0)),
                    transport.Pivots.Min(pivot => Coordinate(pivot, 1)),
                    transport.Pivots.Max(pivot => Coordinate(pivot, 0)),
                    transport.Pivots.Max(pivot => Coordinate(pivot, 1))))
                .OrderByDescending(transport => transport.Length)
                .ToList();
            text.AppendLine($"BELTS, PIPES, CHANNELS ({belts.Count}, {Fmt(belts.Sum(transport => transport.Length))} tiles, longest first):");
            foreach (TransportInfo transport in belts)
            {
                var pivots = transport.Pivots.Select(pivot => $"{Coordinate(pivot, 0)},{Coordinate(pivot, 1)},{Coordinate(pivot, 2)}");
                text.AppendLine($"  {transport.Name} ({transport.Id}){(transport.Constructed ? "" : " [not built]")}: "
                    + $"{Fmt(transport.Length)} tiles, {transport.Pivots.Count - 1} segments: {string.Join(" > ", pivots)}");
            }
        }

        return text.ToString();

        bool Touches(int fromX, int fromY, int toX, int toY) => toX >= areaMinX && fromX <= areaMaxX && toY >= areaMinY && fromY <= areaMaxY;
    }

    private static string BuildingLine(BuildingInfo building)
    {
        var line = new StringBuilder();
        string title = !string.IsNullOrEmpty(building.Title) ? $" \"{building.Title}\"" : "";
        line.Append($"  {building.Name} ({building.Id}){title}: x {building.MinX}..{building.MaxX}, y {building.MinY}..{building.MaxY}, "
            + $"z {building.Z}, rot {building.Rotation}");
        if (building.Reflected == true)
        {
            line.Append(" mirrored");
        }

        if (!building.Constructed)
        {
            line.Append(" [not built]");
        }

        var recipes = (building.Recipes ?? []).Where(recipe => recipe.Length > 0).ToList();
        if (recipes.Count > 0)
        {
            line.Append(" - " + string.Join(", ", recipes));
        }

        return line.ToString();
    }

    /// <summary>One coordinate of a pivot (x, y, z); 0 when the pivot has fewer.</summary>
    private static int Coordinate(int[] pivot, int index) => index < pivot.Length ? pivot[index] : 0;
}
