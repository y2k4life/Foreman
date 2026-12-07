using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>A building that runs recipes, makes power, or houses people, with its costs and tier.</summary>
public sealed class Building
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Description { get; set; }

    /// <summary>The game type of the building, e.g. MachineProto.</summary>
    public string Kind { get; set; } = "";

    public string? Category { get; set; }

    public string? CategoryName { get; set; }

    public int Workers { get; set; }

    public string? MaintenanceProduct { get; set; }

    /// <summary>At the base rate; the current multiplier is in <see cref="RecipesState.Multipliers"/>.</summary>
    public double MaintenancePerMonth { get; set; }

    public int ElectricityConsumedKw { get; set; }

    public int ElectricityProducedKw { get; set; }

    public int MechPowerProducedKw { get; set; }

    public int ComputingConsumed { get; set; }

    public List<ProductQuantity> BuildCosts { get; set; } = new List<ProductQuantity>();

    public int? Tier { get; set; }

    public string? NextTier { get; set; }

    public string? PreviousTier { get; set; }

    /// <summary>Research nodes that unlock it; empty when it is available from the start.</summary>
    public List<string> UnlockedBy { get; set; } = new List<string>();

    /// <summary>Keys of its recipes (<c>Building:RecipeId</c>).</summary>
    public List<string> Recipes { get; set; } = new List<string>();
}
