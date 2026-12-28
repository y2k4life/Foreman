using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>
/// One product (or food group) a provider runs on, per game month (= per minute at 1x): the numbers, what stops if it
/// runs out, and the fix.
/// </summary>
public sealed class VitalsSupply
{
    /// <summary>The product id, or the food category id for a group.</summary>
    public string Product { get; set; } = "";

    public string Name { get; set; } = "";

    public VitalsLevel Level { get; set; }

    /// <summary>What uses it: "Diesel generator and vehicles", "health, Tofu only".</summary>
    public string UsedBy { get; set; } = "";

    public double MadePerMonth { get; set; }

    public double UsedPerMonth { get; set; }

    public double Stored { get; set; }

    /// <summary>No stock: fed straight from its maker by pipe or belt.</summary>
    public bool FedStraight { get; set; }

    public double? RealMinutesLeft { get; set; }

    /// <summary>Its run-out in words: "Electronics stock: empty in 36 min (...)", and why its level is held, if it is.</summary>
    public string? RunOutText { get; set; }

    /// <summary>What stops, in order, if it runs out.</summary>
    public List<string> Impact { get; set; } = new List<string>();

    /// <summary>Why it is not worse, or who else runs on it.</summary>
    public string? ImpactNote { get; set; }

    /// <summary>Why it is in trouble now, first thing next to its level: "Farm (Potato) out of water".</summary>
    public string? Cause { get; set; }

    public VitalsSupplyFix? Fix { get; set; }

    /// <summary>Where it comes from, source first: Crude oil, Distillation (stage II).</summary>
    public List<VitalsChainStep>? From { get; set; }

    /// <summary>For a group (a food group): its products, which stand in for each other.</summary>
    public List<VitalsSupplyMember>? Members { get; set; }
}
