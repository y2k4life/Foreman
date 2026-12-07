namespace Foreman.Application.Domain.Maintenance;

public sealed class MaintenanceDepotInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public bool Paused { get; set; }

    public bool Boosted { get; set; }

    public string State { get; set; } = "";

    public double PerMonthNow { get; set; }
}
