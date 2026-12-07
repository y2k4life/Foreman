using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>What changes during a game: which buildings and recipes are unlocked, and the multipliers in effect.</summary>
public sealed class RecipesState
{
    /// <summary>The <see cref="RecipesResponse.Version"/> these ids belong to.</summary>
    public string Version { get; set; } = "";

    public List<string> UnlockedBuildings { get; set; } = new List<string>();

    /// <summary>Recipe keys (<c>Building:RecipeId</c>) whose building and recipe are both unlocked.</summary>
    public List<string> UnlockedRecipes { get; set; } = new List<string>();

    /// <summary>Crop ids (<see cref="FarmCrop.Crop"/>) that can be planted now; null from a mod older than this list.</summary>
    public List<string>? UnlockedCrops { get; set; }

    public Multipliers Multipliers { get; set; } = new Multipliers();
}
