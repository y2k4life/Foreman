using System.Collections.Generic;

namespace Foreman.Application.Domain.Terrain;

public sealed class CellInfo
{
    public int Cx { get; set; }

    public int Cy { get; set; }

    public int X0 { get; set; }

    public int Y0 { get; set; }

    public int X1 { get; set; }

    public int Y1 { get; set; }

    public int Land { get; set; }

    public int Sea { get; set; }

    public int OffLimits { get; set; }

    public double? HeightMin { get; set; }

    public double? HeightAvg { get; set; }

    public double? HeightMax { get; set; }

    public double? SeaDepthAvg { get; set; }

    public double? SeaDepthMax { get; set; }
    /// <summary>Material index → tiles whose top layer it is.</summary>
    public Dictionary<int, int>? Top { get; set; }
    /// <summary>Material index → mined product quantity within the depth.</summary>
    public Dictionary<int, double>? Quantity { get; set; }
}
