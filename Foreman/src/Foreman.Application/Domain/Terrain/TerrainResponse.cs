using System.Collections.Generic;

namespace Foreman.Application.Domain.Terrain;

public sealed class TerrainResponse
{
    public bool Available { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public int Cell { get; set; }

    public int Depth { get; set; }

    public int MinX { get; set; }

    public int MinY { get; set; }

    public int MaxX { get; set; }

    public int MaxY { get; set; }

    public List<MaterialInfo> Materials { get; set; } = new List<MaterialInfo>();

    public List<CellInfo> Cells { get; set; } = new List<CellInfo>();

    public List<TowerInfo> MineTowers { get; set; } = new List<TowerInfo>();
}
