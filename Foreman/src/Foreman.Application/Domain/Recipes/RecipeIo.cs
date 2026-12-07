namespace Foreman.Application.Domain.Recipes;

/// <summary>One input or output of a recipe.</summary>
public sealed class RecipeIo
{
    public string Product { get; set; } = "";

    /// <summary>Per recipe cycle; for electricity and mechanical power, kW.</summary>
    public double Quantity { get; set; }

    /// <summary>Per game minute (one month); missing for power and for recipes the game does not normalize.</summary>
    public double? PerMinute { get; set; }

    /// <summary>True when the output comes out when the cycle starts.</summary>
    public bool? AtStart { get; set; }
}
