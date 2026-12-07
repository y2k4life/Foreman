using System.Collections.Generic;

namespace Foreman.Application.Domain.Maintenance;

public sealed class MaintenanceResponse
{
    public string Note { get; set; } = "per game month; neededPerMonth is what all maintained buildings and vehicles need now";

    public List<MaintenanceKind> Kinds { get; set; } = new List<MaintenanceKind>();

    public List<MaintenanceDepotInfo> Depots { get; set; } = new List<MaintenanceDepotInfo>();
}
