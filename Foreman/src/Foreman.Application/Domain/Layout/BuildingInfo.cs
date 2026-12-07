using System.Collections.Generic;

namespace Foreman.Application.Domain.Layout;

public sealed class BuildingInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public string Kind { get; set; } = "";

    public string? Title { get; set; }

    public bool Constructed { get; set; }

    public int X { get; set; }

    public int Y { get; set; }

    public int Z { get; set; }

    public int Rotation { get; set; }

    public bool? Reflected { get; set; }

    public int MinX { get; set; }

    public int MinY { get; set; }

    public int MaxX { get; set; }

    public int MaxY { get; set; }

    public List<string>? Recipes { get; set; }
}
