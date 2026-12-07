using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>What a settlement uses per 100 people, at the base rates.</summary>
public sealed class Settlement
{
    public List<SettlementModule> Modules { get; set; } = new List<SettlementModule>();

    public List<Food> Foods { get; set; } = new List<Food>();

    public List<ProductQuantity> HospitalSuppliesPer100PopsPerMonth { get; set; } = new List<ProductQuantity>();

    public double? ComputingPer100Pops { get; set; }

    public double? ElectricityKwPer100Pops { get; set; }
}
