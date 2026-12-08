namespace Foreman.Application.Domain.Terrain;

public sealed class TowerInfo
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int MinX { get; set; }

    public int MinY { get; set; }

    public int MaxX { get; set; }

    public int MaxY { get; set; }
}
