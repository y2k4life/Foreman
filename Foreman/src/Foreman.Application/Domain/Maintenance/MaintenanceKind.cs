using System.Collections.Generic;

namespace Foreman.Application.Domain.Maintenance;

public sealed class MaintenanceKind
{
    public string Product { get; set; } = "";

    public string Name { get; set; } = "";

    public int Stored { get; set; }

    public int Capacity { get; set; }

    public double NeededPerMonth { get; set; }

    public double NeededMaxPerMonth { get; set; }

    public double ChangeLastMonth { get; set; }

    /// <summary>
    /// Game months until the first built building of this tier falls under 75% of its own points (breakdowns possible)
    /// if nothing refills them, at its full monthly cost; 0 when one already has; null when none spends any.
    /// </summary>
    public double? MonthsToWear { get; set; }

    /// <summary>The building that falls under 75% first.</summary>
    public string? WearsFirst { get; set; }

    public long ProducedLastMonth { get; set; }

    public long ConsumedLastMonth { get; set; }

    public List<MaintenanceConsumer> Consumers { get; set; } = new List<MaintenanceConsumer>();
}
