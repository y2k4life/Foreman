namespace Foreman.Application.Domain.Farms;

public sealed class CropInfo
{
    public string Crop { get; set; } = "";

    public string Name { get; set; } = "";

    public string Product { get; set; } = "";

    public bool Started { get; set; }

    public int Growth { get; set; }

    public double MonthsToHarvest { get; set; }

    public double MonthsToGrow { get; set; }

    public int HarvestEstimate { get; set; }

    public bool MissingWater { get; set; }

    public int DaysMissingWater { get; set; }

    public bool WillDrySoon { get; set; }
}
