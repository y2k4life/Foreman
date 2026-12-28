using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>An input up the chain as the run-out took it: its stock, what its makers make, what others take, its own inputs.</summary>
public sealed class VitalsInputNode
{
    /// <summary>Its place in <see cref="VitalsStockInputs.Inputs"/>.</summary>
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public double Stock { get; set; }

    public double PerMonth { get; set; }

    public double OthersPerMonth { get; set; }

    public List<VitalsInputUse> Uses { get; set; } = new List<VitalsInputUse>();
}
