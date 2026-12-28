using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>A maker of a stock as the chain run-out took it.</summary>
public sealed class VitalsMakerInputs
{
    public string Name { get; set; } = "";

    /// <summary>"making", "stopped" or "starved".</summary>
    public string State { get; set; } = "";

    /// <summary>Its full output a game month.</summary>
    public double PerMonth { get; set; }

    /// <summary>Its output depends on the weather (a rain-fed farm).</summary>
    public bool Uncertain { get; set; }

    /// <summary>Counted at what it made lately (an excavator).</summary>
    public bool Observed { get; set; }

    /// <summary>The share of last month it worked (0 to 1); left out when not known.</summary>
    public double? WorkedShare { get; set; }

    public List<VitalsInputUse> Uses { get; set; } = new List<VitalsInputUse>();
}
