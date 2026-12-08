using System.Collections.Generic;

namespace Foreman.Application.Domain.Farms;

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

    /// <summary>Water in the farm's irrigation tank, delivered by pipe, waiting to go into the soil.</summary>
    public int IrrigationWater { get; set; }

    /// <summary>Size of the irrigation tank; 0 for farms without irrigation.</summary>
    public int IrrigationWaterCapacity { get; set; }

    /// <summary>Fertilizer held in the farm's own tank, waiting to be spread.</summary>
    public int Fertilizer { get; set; }

    /// <summary>Size of the farm's fertilizer tank; 0 for farms without irrigation and fertilizer support.</summary>
    public int FertilizerCapacity { get; set; }

    public List<string> Rotation { get; set; } = new List<string>();

    public int RotationIndex { get; set; }

    public double RotationMonths { get; set; }

    public List<ProductAmount> YieldPerYear { get; set; } = new List<ProductAmount>();

    public List<ProductAmount> Waiting { get; set; } = new List<ProductAmount>();
}
