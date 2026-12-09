using System.Collections.Generic;

namespace Foreman.Application.Domain.History;

/// <summary>One statistic the game records over time, such as electricity generated or Unity spent.</summary>
public sealed class HistorySeries
{
    /// <summary>Unique, e.g. <c>power.generated</c> or <c>maintenance.Product_Virtual_MaintenanceT1.consumed</c>.</summary>
    public string Id { get; set; } = "";

    /// <summary>
    /// What it belongs to: <c>power</c>, <c>maintenance</c>, <c>unity</c>, <c>health</c>, <c>people</c> or <c>needs</c>.
    /// </summary>
    public string Group { get; set; } = "";

    /// <summary>For maintenance the maintenance product, for needs the need id; empty otherwise.</summary>
    public string Subject { get; set; } = "";

    /// <summary>Readable name, e.g. "Generated" or "Maintenance I used".</summary>
    public string Name { get; set; } = "";

    /// <summary><c>kW</c>, <c>per month</c>, <c>% per month</c> (health), <c>units</c>, <c>people</c> or <c>%</c>.</summary>
    public string Unit { get; set; } = "";

    /// <summary>Oldest first; the last value is the newest full period.</summary>
    public List<double> Values { get; set; } = new List<double>();

    /// <summary>
    /// With <c>forecast=N</c>: the next N periods if the trend keeps going, fitted on up to 24 periods; left out when
    /// the series is too short or arrives in single batches.
    /// </summary>
    public List<double>? Forecast { get; set; }
}
