using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>
/// A vital read as one chain: what is asked (the demand), the buildings that give it (providers), what they run on
/// (supplies) and where that comes from. Power, maintenance (one per tier), fuel and food.
/// </summary>
public sealed class VitalsDemand
{
    /// <summary>The row it belongs to: POWER, MAINTENANCE, FUEL or FOOD.</summary>
    public string Area { get; set; } = "";

    /// <summary>"kW" for power; "perMonth" (per game month = per minute at 1x) for what is made and kept.</summary>
    public string Unit { get; set; } = "perMonth";

    /// <summary>Used (or needed) now.</summary>
    public double Used { get; set; }

    /// <summary>What the providers can give together at most; 0 when they have no fixed most (fuel stations).</summary>
    public double Available { get; set; }

    /// <summary>What the providers give now, when a stock takes up the gap to the use; null for power.</summary>
    public double? Made { get; set; }

    /// <summary>The stock between made and used: Maintenance I 4004 of 4200.</summary>
    public VitalsStock? Stock { get; set; }

    /// <summary>
    /// Every running maker is idle because there is no room for what it makes (the stock is full): made is low because
    /// nothing is taken away, not because it falls short.
    /// </summary>
    public bool Waiting { get; set; }

    public List<VitalsProvider> Providers { get; set; } = new List<VitalsProvider>();
}
