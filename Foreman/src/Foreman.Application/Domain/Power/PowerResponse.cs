using System.Collections.Generic;

namespace Foreman.Application.Domain.Power;

public sealed class PowerResponse
{
    public bool SpinUpKnown { get; set; }

    public GridNow? Grid { get; set; }

    public RecentGrid? Recent { get; set; }

    public List<ProducerInfo> Producers { get; set; } = new List<ProducerInfo>();

    public List<ConsumerInfo> Consumers { get; set; } = new List<ConsumerInfo>();

    public List<ShaftInfo> Shafts { get; set; } = new List<ShaftInfo>();

    public List<BoilerInfo> Boilers { get; set; } = new List<BoilerInfo>();
}
