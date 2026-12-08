namespace Foreman.Application.Domain.Recipes;

/// <summary>
/// The game's multipliers in effect now, in percent (100 = base rate). Each one already combines the difficulty
/// settings, edicts and research bonuses, the same values the game applies. Construction costs are already in the
/// building costs of <see cref="RecipesResponse"/>: the game rescales them in place.
/// </summary>
public sealed class Multipliers
{
    public double MaintenanceConsumptionPct { get; set; } = 100;

    public double MaintenanceProductionPct { get; set; } = 100;

    public double FarmYieldPct { get; set; } = 100;

    public double FarmWaterConsumptionPct { get; set; } = 100;

    public double RainYieldPct { get; set; } = 100;

    public double FoodConsumptionPct { get; set; } = 100;

    public double SettlementConsumptionPct { get; set; } = 100;

    public double HousingCapacityPct { get; set; } = 100;

    public double UnityProductionPct { get; set; } = 100;

    public double ConstructionCostsPct { get; set; } = 100;

    public double ResearchStepsPct { get; set; } = 100;

    public double SolarPowerPct { get; set; } = 100;

    public double MiningPct { get; set; } = 100;

    public double VehiclesFuelConsumptionPct { get; set; } = 100;

    public double ShipsFuelConsumptionPct { get; set; } = 100;
}
