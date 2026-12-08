using System.Collections.Generic;

namespace Foreman.Application.Domain.Network;

public sealed class BalancerInfo
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public bool Paused { get; set; }

    public bool EvenInputs { get; set; }

    public bool EvenOutputs { get; set; }

    public List<BalancerPortInfo> Ports { get; set; } = new List<BalancerPortInfo>();
}
