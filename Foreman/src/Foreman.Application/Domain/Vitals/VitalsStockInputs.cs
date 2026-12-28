using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>One stock as the chain run-out took it: the stock, its use, its makers and their inputs, and the level given.</summary>
public sealed class VitalsStockInputs
{
    /// <summary>What the level is kept for: "maintenance.Product_Virtual_MaintenanceT1", "food", "supply.Product_Diesel.Critical".</summary>
    public string Key { get; set; } = "";

    public string Measure { get; set; } = "";

    public string Unit { get; set; } = "";

    public double Stored { get; set; }

    /// <summary>The most it holds; null when unlimited.</summary>
    public double? Capacity { get; set; }

    /// <summary>Used each game month, oldest first.</summary>
    public List<double> UsedMonths { get; set; } = new List<double>();

    /// <summary>The stock each game month, oldest first; null when the rule was not given it.</summary>
    public List<double>? StoredMonths { get; set; }

    public double LeadMonths { get; set; }

    public double HarmAfterMonths { get; set; }

    public VitalsLevel MaxLevel { get; set; }

    public List<VitalsMakerInputs> Makers { get; set; } = new List<VitalsMakerInputs>();

    /// <summary>Every input up the chain, once each; makers and inputs name them by <see cref="VitalsInputNode.Id"/>.</summary>
    public List<VitalsInputNode> Inputs { get; set; } = new List<VitalsInputNode>();

    /// <summary>The level the rule gave.</summary>
    public VitalsLevel Level { get; set; }

    /// <summary>The level shown after the hold (worse at once, better after the lead time).</summary>
    public VitalsLevel Shown { get; set; }

    public double? RealMinutesLeft { get; set; }
}
