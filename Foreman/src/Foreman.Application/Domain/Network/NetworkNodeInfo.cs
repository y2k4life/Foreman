using System.Collections.Generic;

namespace Foreman.Application.Domain.Network;

public sealed class NetworkNodeInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public string Kind { get; set; } = "";

    /// <summary>False while the building is placed but not built yet; left out once built.</summary>
    public bool? Built { get; set; }

    public string? Title { get; set; }

    public List<string>? Recipes { get; set; }

    public string? Product { get; set; }

    public int? Quantity { get; set; }

    public int? Capacity { get; set; }

    public List<PortInfo> Ports { get; set; } = new List<PortInfo>();
}
