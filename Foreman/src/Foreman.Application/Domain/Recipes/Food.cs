namespace Foreman.Application.Domain.Recipes;

/// <summary>A food people eat, at the base consumption (the current multiplier is in <see cref="Multipliers"/>).</summary>
public sealed class Food
{
    public string Product { get; set; } = "";

    public string Category { get; set; } = "";

    public bool CategoryHasHealthBenefit { get; set; }

    public double Per100PopsPerMonth { get; set; }

    public double UnityProvided { get; set; }
}
