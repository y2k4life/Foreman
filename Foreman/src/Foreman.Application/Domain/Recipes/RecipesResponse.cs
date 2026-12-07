using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>
/// The game data that does not change while a game runs: products, buildings, recipes, farms, settlement needs and
/// the research tree. Rates are the base rates; <see cref="RecipesState"/> has what is unlocked and the multipliers.
/// </summary>
public sealed class RecipesResponse
{
    /// <summary>Changes only when the data changes (another game version or other mods): clients can keep a copy.</summary>
    public string Version { get; set; } = "";

    public List<Product> Products { get; set; } = new List<Product>();

    public List<Building> Buildings { get; set; } = new List<Building>();

    public List<Recipe> Recipes { get; set; } = new List<Recipe>();

    public Farming Farming { get; set; } = new Farming();

    public Settlement Settlement { get; set; } = new Settlement();

    public List<ResearchNode> Research { get; set; } = new List<ResearchNode>();
}
