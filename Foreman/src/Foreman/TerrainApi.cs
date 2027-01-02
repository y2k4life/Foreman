using System;
using System.Collections.Generic;
using System.Linq;
using Foreman.Application.Domain.Terrain;
using Foreman.Application.Http;
using Mafi;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Buildings.Mine;
using Mafi.Core.Entities;
using Mafi.Core.Products;
using Mafi.Core.Terrain;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// Read-only route for the map's terrain, summed over square cells: land and sea tiles, ground height, sea depth, the
/// material on top, and how much of each material lies within a depth below the surface (as the product a mine gets
/// from it). Plus each mine control tower's area. Heights are in tiles; the sea surface is height 0, so sea depth is
/// minus the seabed height. A mined tile³ gives 2 units of its product times the material's mined multiplier.
/// The scan reads every tile once and is cached for 60 game-independent seconds per cell size and depth.
/// </summary>
internal sealed class TerrainApi
{
    private readonly IEntitiesManager _entities;
    private readonly Option<TerrainManager> _terrain;
    private string _cacheKey = "";
    private byte[] _cacheJson = Array.Empty<byte>();
    private DateTime _cacheTime = DateTime.MinValue;

    public TerrainApi(IEntitiesManager entities, Option<TerrainManager> terrain)
    {
        _entities = entities;
        _terrain = terrain;
    }

    private static double Round(double v, int digits = 2) => Math.Round(v, digits);

    [WebRoute("/api/v1/mod/foreman/terrain", WebRouteStage.Sim, "GET",
        "Foreman: terrain summed over square cells ('cell' tiles, 8-128, default 32). Per cell: land, sea and " +
        "off-limits tiles, ground height (min, avg, max), sea depth (avg, max), the top material's tiles, and the " +
        "quantity of each mined product within 'depth' tiles below the surface (1-60, default 20). Materials are listed " +
        "once and referred to by index. Also each mine control tower's area. Optional area: minX, minY, maxX, maxY.")]
    private WebRouteResponse Terrain(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray.Create("cell", "depth", "minX", "minY", "maxX", "maxY"),
            out WebRouteResponse error))
        {
            return error;
        }

        if (!_terrain.HasValue)
        {
            return WebRouteResponse.Json("{\"available\":false}");
        }

        TerrainManager tm = _terrain.Value;
        int cell = Clamp(Query(request, "cell", 32), 8, 128);
        int depth = Clamp(Query(request, "depth", 20), 1, 60);
        int minX = Clamp(Query(request, "minX", 0), 0, tm.TerrainWidth - 1);
        int minY = Clamp(Query(request, "minY", 0), 0, tm.TerrainHeight - 1);
        int maxX = Clamp(Query(request, "maxX", tm.TerrainWidth - 1), minX, tm.TerrainWidth - 1);
        int maxY = Clamp(Query(request, "maxY", tm.TerrainHeight - 1), minY, tm.TerrainHeight - 1);
        string key = $"{cell}/{depth}/{minX}/{minY}/{maxX}/{maxY}";
        if (key == _cacheKey && (DateTime.UtcNow - _cacheTime).TotalSeconds < 60)
        {
            return RouteJson.Cached(_cacheJson, timer);
        }

        TerrainResponse scan = Scan(tm, cell, depth, minX, minY, maxX, maxY);
        double collect = timer.ElapsedMilliseconds;
        RouteTimer write = RouteTimer.Start();
        _cacheJson = RouteJson.Write(scan);
        _cacheKey = key;
        _cacheTime = DateTime.UtcNow;
        return RouteJson.Timed(
            WebRouteResponse.Bytes(RouteJson.ContentType, _cacheJson), collect, write.ElapsedMilliseconds);
    }

    private static int Query(WebRouteRequest request, string name, int fallback) =>
        request.TryGetQuery(name, out string v) && int.TryParse(v, out int n) ? n : fallback;

    private static int Clamp(int v, int min, int max) => v < min ? min : v > max ? max : v;

    private TerrainResponse Scan(TerrainManager tm, int cellSize, int depth, int minX, int minY, int maxX, int maxY)
    {
        TerrainMaterialsSlimIdManager ids = tm.TerrainMaterialSlimIdManager;
        int bedrock = tm.Bedrock.SlimId.Value;
        // Per material slim id: index in the output list (or -1 until first seen), quantity per tile³.
        var index = new int[256];
        for (int i = 0; i < index.Length; i++)
        {
            index[i] = -1;
        }

        var materials = new List<MaterialInfo>();
        var perTileCubed = new double[256];
        int MaterialIndex(int slim)
        {
            if (index[slim] >= 0)
            {
                return index[slim];
            }

            TerrainMaterialProto proto = ids.ResolveOrPhantom(new TerrainMaterialSlimId((byte)slim));
            // The game's own amount: the base 2 per tile³ × the material's multiplier × the save's mining multiplier
            // (difficulty, research), kept up to date by the proto itself when that property changes.
            perTileCubed[slim] = proto.MinedQuantityPerTileCubed.Value.ToDouble();
            index[slim] = materials.Count;
            materials.Add(new MaterialInfo
            {
                Index = materials.Count,
                Id = proto.Id.Value,
                Name = proto.Strings.Name.TranslatedString,
                Product = proto.MinedProduct?.Id.Value,
                ProductName = proto.MinedProduct?.Strings.Name.TranslatedString,
                PerTileCubed = Round(perTileCubed[slim]),
            });
            return index[slim];
        }

        var response = new TerrainResponse
        {
            Available = true,
            Width = tm.TerrainWidth,
            Height = tm.TerrainHeight,
            Cell = cellSize,
            Depth = depth,
            MinX = minX,
            MinY = minY,
            MaxX = maxX,
            MaxY = maxY,
        };
        var top = new Dictionary<int, int>();
        var volume = new Dictionary<int, double>();
        Fix32 depthFix = depth.ToFix32();
        for (int cy = minY / cellSize; cy <= maxY / cellSize; cy++)
        {
            for (int cx = minX / cellSize; cx <= maxX / cellSize; cx++)
            {
                int x0 = Math.Max(minX, cx * cellSize), y0 = Math.Max(minY, cy * cellSize);
                int x1 = Math.Min(maxX, cx * cellSize + cellSize - 1), y1 = Math.Min(maxY, cy * cellSize + cellSize - 1);
                int land = 0;
                int sea = 0;
                int offLimits = 0;
                double hMin = double.MaxValue;
                double hMax = double.MinValue;
                double hSum = 0;
                double seaDepthSum = 0;
                double seaDepthMax = 0;
                top.Clear();
                volume.Clear();
                for (int y = y0; y <= y1; y++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        Tile2iIndex ti = tm.GetTileIndex(x, y);
                        if (tm.IsOffLimits(ti))
                        {
                            offLimits++;
                            continue;
                        }

                        double h = tm.GetHeight(ti).Value.ToDouble();
                        if (tm.IsOcean(ti))
                        {
                            sea++;
                            double d = Math.Max(0, -h);
                            seaDepthSum += d;
                            if (d > seaDepthMax)
                            {
                                seaDepthMax = d;
                            }
                        }
                        else
                        {
                            land++;
                            hSum += h;
                            if (h < hMin)
                            {
                                hMin = h;
                            }

                            if (h > hMax)
                            {
                                hMax = h;
                            }
                        }

                        Fix32 left = depthFix;
                        bool first = true;
                        foreach (TerrainMaterialThicknessSlim layer in new TerrainLayerEnumerator(tm, ti))
                        {
                            int slim = layer.SlimIdRaw;
                            if (slim == bedrock || left <= Fix32.Zero)
                            {
                                break;
                            }

                            Fix32 thick = layer.Thickness.Value;
                            if (thick <= Fix32.Zero)
                            {
                                continue;
                            }

                            int mi = MaterialIndex(slim);
                            if (first)
                            {
                                top[mi] = top.TryGetValue(mi, out int t) ? t + 1 : 1;
                                first = false;
                            }

                            Fix32 used = thick < left ? thick : left;
                            left -= used;
                            double qty = used.ToDouble() * perTileCubed[slim];
                            volume[mi] = volume.TryGetValue(mi, out double v) ? v + qty : qty;
                        }
                    }
                }

                if (land + sea == 0)
                {
                    continue;
                }

                response.Cells.Add(new CellInfo
                {
                    Cx = cx,
                    Cy = cy,
                    X0 = x0,
                    Y0 = y0,
                    X1 = x1,
                    Y1 = y1,
                    Land = land,
                    Sea = sea,
                    OffLimits = offLimits,
                    HeightMin = land > 0 ? Round(hMin, 1) : (double?)null,
                    HeightAvg = land > 0 ? Round(hSum / land, 1) : (double?)null,
                    HeightMax = land > 0 ? Round(hMax, 1) : (double?)null,
                    SeaDepthAvg = sea > 0 ? Round(seaDepthSum / sea, 1) : (double?)null,
                    SeaDepthMax = sea > 0 ? Round(seaDepthMax, 1) : (double?)null,
                    Top = top.OrderByDescending(p => p.Value).ToDictionary(p => p.Key, p => p.Value),
                    Quantity = volume.Where(p => p.Value >= 1).OrderByDescending(p => p.Value)
                        .ToDictionary(p => p.Key, p => Math.Round(p.Value)),
                });
            }
        }

        response.Materials = materials;
        foreach (MineTower tower in _entities.GetAllEntitiesOfType<MineTower>().OrderBy(t => t.Id.Value))
        {
            var area = tower.Area;
            response.MineTowers.Add(new TowerInfo
            {
                Id = tower.Id.Value,
                Name = tower.Prototype.Strings.Name.TranslatedString,
                Title = tower is IObjectWithCustomTitle t && t.CustomTitle.HasValue && !string.IsNullOrWhiteSpace(t.CustomTitle.Value)
                    ? t.CustomTitle.Value : null,
                X = tower.CenterTile.X,
                Y = tower.CenterTile.Y,
                MinX = area.BoundingBoxMin.X,
                MinY = area.BoundingBoxMin.Y,
                MaxX = area.BoundingBoxMax.X,
                MaxY = area.BoundingBoxMax.Y,
            });
        }

        return response;
    }
}
