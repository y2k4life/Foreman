using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>One recipe in one building; the same recipe in two buildings is two entries.</summary>
public sealed class Recipe
{
    /// <summary><c>Building:RecipeId</c>.</summary>
    public string Key { get; set; } = "";

    public string RecipeId { get; set; } = "";

    public string Building { get; set; } = "";

    public double DurationSec { get; set; }

    public double ElectricityKw { get; set; }

    public int ComputingConsumed { get; set; }

    public int Workers { get; set; }

    public List<RecipeIo> Inputs { get; set; } = new List<RecipeIo>();

    public List<RecipeIo> Outputs { get; set; } = new List<RecipeIo>();
}
