using System.Collections.Generic;

namespace Foreman.Domain.Network;

public sealed class PortInfo
{
    public string Name { get; set; } = "";

    public string Type { get; set; } = "";

    public List<LinkEnd> To { get; set; } = new List<LinkEnd>();

    public List<LinkEnd> From { get; set; } = new List<LinkEnd>();
}
