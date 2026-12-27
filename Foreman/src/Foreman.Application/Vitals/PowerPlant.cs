namespace Foreman.Application.Vitals;

/// <summary>
/// One power plant as the Power rule takes it: what it can really give now, and whether it can be relied on. A shaft
/// counts what its generators can give with the turbines that are not starved; a sporadic one (its turbines were short
/// of input for part of last month, such as a shaft that burns oil by-products) is uncertain.
/// </summary>
public sealed class PowerPlant
{
    public PowerPlant(string name, double kw, bool uncertain = false, string? why = null)
    {
        Name = name;
        Kw = kw;
        Uncertain = uncertain;
        Why = why;
    }

    /// <summary>"main shaft 1643", "9 Diesel generators".</summary>
    public string Name { get; }

    /// <summary>What it can give now, in kW; for an uncertain plant, what it gives when it gets its input.</summary>
    public double Kw { get; }

    public bool Uncertain { get; }

    /// <summary>Why it is uncertain: "its turbines were short of Steam (high) 67% of last month".</summary>
    public string? Why { get; }
}
