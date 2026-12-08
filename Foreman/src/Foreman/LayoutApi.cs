using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Foreman.Application.Domain.Layout;
using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Storages;
using Mafi.Core.Entities;
using Mafi.Core.Entities.Static;
using Mafi.Core.Entities.Static.Layout;
using Mafi.Core.Factory.Lifts;
using Mafi.Core.Factory.Machines;
using Mafi.Core.Factory.Transports;
using Mafi.Core.Factory.Zippers;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route with where things are on the map: every building's center tile, rotation and footprint
/// (the tiles it covers, as a bounding box), and every belt, pipe and molten channel as its pivot points.
/// Ids match <c>/api/v1/mod/foreman/network</c> and <c>/api/v1/mod/foreman/buildings</c>, so a map can be joined with flows.
/// Optional <c>minX</c>, <c>minY</c>, <c>maxX</c>, <c>maxY</c> keep only what touches that tile area.
/// </summary>
internal sealed class LayoutApi
{
    private static readonly ImmutableArray<string> s_parameters = ImmutableArray.Create("minX", "minY", "maxX", "maxY");

    private readonly IEntitiesManager _entities;

    public LayoutApi(IEntitiesManager entities)
    {
        _entities = entities;
    }

    [WebRoute("/api/v1/mod/foreman/layout", WebRouteStage.Sim, "GET",
        "Foreman: map positions. Buildings with center tile (x, y, z), rotation in degrees, reflection and footprint " +
        "bounds (minX, minY, maxX, maxY, inclusive tiles); belts, pipes and molten channels as pivot points [x, y, z]. " +
        "Optional minX, minY, maxX, maxY keep only what touches that area.")]
    private WebRouteResponse Layout(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(s_parameters, out WebRouteResponse error))
        {
            return error;
        }

        int minX = ReadInt(request, "minX", int.MinValue);
        int minY = ReadInt(request, "minY", int.MinValue);
        int maxX = ReadInt(request, "maxX", int.MaxValue);
        int maxY = ReadInt(request, "maxY", int.MaxValue);
        bool Touches(int x0, int y0, int x1, int y1) => x1 >= minX && x0 <= maxX && y1 >= minY && y0 <= maxY;

        var response = new LayoutResponse();
        foreach (StaticEntity e in _entities.GetAllEntitiesOfType<StaticEntity>())
        {
            if (e is Transport t)
            {
                ImmutableArray<Tile3i> pivots = t.Trajectory.Pivots;
                if (pivots.Length == 0)
                {
                    continue;
                }

                var points = new List<int[]>(pivots.Length);
                int x0 = int.MaxValue;
                int y0 = int.MaxValue;
                int x1 = int.MinValue;
                int y1 = int.MinValue;
                foreach (Tile3i p in pivots)
                {
                    points.Add(new[] { p.X, p.Y, p.Z });
                    x0 = Math.Min(x0, p.X);
                    y0 = Math.Min(y0, p.Y);
                    x1 = Math.Max(x1, p.X);
                    y1 = Math.Max(y1, p.Y);
                }

                if (!Touches(x0, y0, x1, y1))
                {
                    continue;
                }

                response.Transports.Add(new TransportInfo
                {
                    Id = t.Id.Value,
                    Building = t.Prototype.Id.Value,
                    Name = t.Prototype.Strings.Name.TranslatedString,
                    Constructed = t.IsConstructed,
                    Length = t.Trajectory.TrajectoryLength.Value.ToIntRounded(),
                    Pivots = points,
                });
                continue;
            }

            Tile3i center = e.CenterTile;
            int bx0 = center.X;
            int by0 = center.Y;
            int bx1 = center.X;
            int by1 = center.Y;
            foreach (OccupiedTileRelative tile in e.OccupiedTiles)
            {
                int x = center.X + tile.RelativeX;
                int y = center.Y + tile.RelativeY;
                bx0 = Math.Min(bx0, x);
                by0 = Math.Min(by0, y);
                bx1 = Math.Max(bx1, x);
                by1 = Math.Max(by1, y);
            }

            if (!Touches(bx0, by0, bx1, by1))
            {
                continue;
            }

            var info = new BuildingInfo
            {
                Id = e.Id.Value,
                Building = e.Prototype.Id.Value,
                Name = e.Prototype.Strings.Name.TranslatedString,
                Kind = KindOf(e),
                Title = e is IObjectWithCustomTitle ct && ct.CustomTitle.HasValue && !string.IsNullOrWhiteSpace(ct.CustomTitle.Value)
                    ? ct.CustomTitle.Value : null,
                Constructed = e.IsConstructed,
                X = center.X,
                Y = center.Y,
                Z = center.Z,
                MinX = bx0,
                MinY = by0,
                MaxX = bx1,
                MaxY = by1,
            };
            if (e is LayoutEntityBase le)
            {
                info.Rotation = le.Transform.Rotation.AngleIndex * 90;
                info.Reflected = le.Transform.IsReflected ? true : (bool?)null;
            }

            if (e is Machine m)
            {
                info.Recipes = m.RecipesAssigned.AsEnumerable().Select(r => r.Id.Value).OrderBy(x => x).ToList();
            }

            response.Buildings.Add(info);
        }

        return RouteJson.Response(response, timer);
    }

    private static string KindOf(StaticEntity e) =>
        e is Machine ? "machine"
        : e is StorageBase ? "storage"
        : e is Zipper || e is MiniZipper ? "balancer"
        : e is Lift ? "lift"
        : "other";

    private static int ReadInt(WebRouteRequest request, string name, int fallback) =>
        request.TryGetQuery(name, out string value) && int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int result)
            ? result : fallback;
}
