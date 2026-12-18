namespace Foreman.Application.Domain.Vitals;

/// <summary>One product in a group supply: Potato in Carbs.</summary>
public sealed class VitalsSupplyMember
{
    public string Product { get; set; } = "";

    public string Name { get; set; } = "";

    public double MadePerMonth { get; set; }

    public double UsedPerMonth { get; set; }

    public double Stored { get; set; }
}
