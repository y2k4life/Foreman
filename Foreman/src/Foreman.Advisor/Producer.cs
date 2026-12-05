namespace Foreman.Advisor;

/// <summary>
/// A way to produce something, unified across machine recipes, farm crops and animal farms.
/// Rates are per minute; power products (electricity, mechanical power) are in kW.
/// </summary>
public sealed class Producer
{
    /// <summary><c>building:recipe</c> for a machine, <c>farm:crop</c> for a crop, the building ID for an animal farm.</summary>
    public string Key { get; init; } = "";

    public string Building { get; init; } = "";

    /// <summary><c>recipe</c>, <c>farm</c> or <c>animal farm</c>.</summary>
    public string Kind { get; init; } = "";

    /// <summary>The recipe or crop id research unlocks (besides the building); null for an animal farm.</summary>
    public string? Unlock { get; init; }

    public IReadOnlyList<Quantity> Inputs { get; init; } = [];

    public IReadOnlyList<Quantity> Outputs { get; init; } = [];

    public double ElectricityKw { get; init; }

    public int Workers { get; init; }

    public int Computing { get; init; }

    public double OutputRate(string product) => Outputs.Where(output => output.Product == product).Sum(output => output.Value);

    public double InputRate(string product) => Inputs.Where(input => input.Product == product).Sum(input => input.Value);
}
