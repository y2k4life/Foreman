using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>One kind of building that meets a demand: Diesel generator ×2, giving 0.4 of 0.8 MW, burning diesel.</summary>
public sealed class VitalsProvider
{
    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public int Count { get; set; }

    public int Working { get; set; }

    /// <summary>What it gives now, in the demand's unit.</summary>
    public double Output { get; set; }

    /// <summary>What it can give at most; 0 when there is no fixed most.</summary>
    public double Max { get; set; }

    /// <summary>The worst of its supplies.</summary>
    public VitalsLevel Level { get; set; }

    /// <summary>How it gives it, when that is not plain: "steam from 2 boilers".</summary>
    public string? Note { get; set; }

    /// <summary>Why the buildings themselves are in trouble, when they are: "Diesel generator (3 of 3) paused".</summary>
    public string? Cause { get; set; }

    /// <summary>What happens while they stay that way, in order: "Power 1.04 MW short", "Machines slow down".</summary>
    public List<string>? Impact { get; set; }

    /// <summary>The one thing to do about the buildings themselves.</summary>
    public VitalsSupplyFix? Fix { get; set; }

    /// <summary>What it runs on; none for solar.</summary>
    public List<VitalsSupply> Supplies { get; set; } = new List<VitalsSupply>();

    /// <summary>Each of its buildings with its state, for Show on map.</summary>
    public List<VitalsEntity>? Entities { get; set; }
}
