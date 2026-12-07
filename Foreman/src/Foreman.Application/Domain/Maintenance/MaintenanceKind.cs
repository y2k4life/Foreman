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

    public long ProducedLastMonth { get; set; }

    public long ConsumedLastMonth { get; set; }

    public List<MaintenanceConsumer> Consumers { get; set; } = new List<MaintenanceConsumer>();
}
