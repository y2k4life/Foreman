namespace Foreman.Application.Domain.Recipes;

/// <summary>A settlement module (water, waste, goods, ...) and what it takes and gives per 100 people.</summary>
public sealed class SettlementModule
{
    public string Id { get; set; } = "";

    public string Need { get; set; } = "";

    public string Input { get; set; } = "";

    public double InputPer100PopsPerMonth { get; set; }

    public string? Output { get; set; }

    public double? OutputPer100PopsPerMonth { get; set; }

    public int ElectricityConsumedKw { get; set; }
}
