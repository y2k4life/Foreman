using System.Collections.Generic;

namespace Foreman.Application.Domain.Layout;

public sealed class LayoutResponse
{
    public List<BuildingInfo> Buildings { get; set; } = new List<BuildingInfo>();

    public List<TransportInfo> Transports { get; set; } = new List<TransportInfo>();
}
