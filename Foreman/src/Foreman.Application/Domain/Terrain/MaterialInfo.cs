namespace Foreman.Application.Domain.Terrain;

public sealed class MaterialInfo
{
    public int Index { get; set; }

    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Product { get; set; }

    public string? ProductName { get; set; }

    public double PerTileCubed { get; set; }
}
