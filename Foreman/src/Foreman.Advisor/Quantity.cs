namespace Foreman.Advisor;

/// <summary>An amount of one product per minute (kW for electricity and mechanical power).</summary>
public sealed class Quantity
{
    public string Product { get; init; } = "";

    public double Value { get; init; }
}
