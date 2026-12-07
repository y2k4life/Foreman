namespace Foreman.Application.Domain.Recipes;

/// <summary>A crop on one kind of farm, at the base farm yield (the current multiplier is in <see cref="Multipliers"/>).</summary>
public sealed class FarmCrop
{
    public string Farm { get; set; } = "";

    public string Crop { get; set; } = "";

    public string Product { get; set; } = "";

    public double YieldPerHarvest { get; set; }

    public int DaysToGrow { get; set; }

    public double YieldPerMonth { get; set; }

    public double WaterPerDay { get; set; }

    public double FertilityPerDayPct { get; set; }
}
