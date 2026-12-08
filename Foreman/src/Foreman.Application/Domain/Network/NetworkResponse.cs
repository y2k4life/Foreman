using System.Collections.Generic;

namespace Foreman.Application.Domain.Network;

public sealed class NetworkResponse
{
    public List<NetworkNodeInfo> Nodes { get; set; } = new List<NetworkNodeInfo>();

    public List<BalancerInfo> Balancers { get; set; } = new List<BalancerInfo>();
}
