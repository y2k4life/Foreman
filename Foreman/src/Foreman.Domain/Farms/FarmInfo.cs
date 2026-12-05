using System.Collections.Generic;

namespace Foreman.Domain.Farms;

public sealed class FarmInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public bool Constructed { get; set; }

    public bool Paused { get; set; }

    public string State { get; set; } = "";

    public CropInfo? Crop { get; set; }

    public bool Irrigating { get; set; }

    public int SoilWater { get; set; }

    public int SoilWaterCapacity { get; set; }

    public double WaterNeedPerMonth { get; set; }

    public int Fertility { get; set; }

    public int FertilityTarget { get; set; }

    public double FertilityNeededPerDay { get; set; }

    public List<string> Rotation { get; set; } = new List<string>();

    public int RotationIndex { get; set; }

    public double RotationMonths { get; set; }

    public List<ProductAmount> YieldPerYear { get; set; } = new List<ProductAmount>();

    public List<ProductAmount> Waiting { get; set; } = new List<ProductAmount>();
}
