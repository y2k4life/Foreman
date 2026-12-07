namespace Foreman.Application.Domain.Maintenance;

public sealed class MaintenanceConsumer
{
    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public int Count { get; set; }

    public double DemandPerMonth { get; set; }
}
