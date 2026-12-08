using System.Collections.Generic;

namespace Foreman.Application.Domain.Network;

public sealed class BalancerPortInfo
{
    public string Name { get; set; } = "";

    public string Side { get; set; } = "";

    public bool Priority { get; set; }

    public List<LinkEnd> Ends { get; set; } = new List<LinkEnd>();
}
