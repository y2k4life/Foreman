using System.Collections.Generic;

namespace Foreman.Application.Domain.Wells;

public sealed class ReserveInfo
{
    public string Product { get; set; } = "";

    public string? Name { get; set; }

    public int Quantity { get; set; }

    public int Capacity { get; set; }

    public int PercentFull { get; set; }

    public double? Emergency { get; set; }

    public bool RefillsFromRain { get; set; }

    public int? RefillPerMonthNow { get; set; }

    public int? RefillThisYear { get; set; }

    public double DrawPerMonth { get; set; }

    public List<PumpInfo> Pumps { get; set; } = new List<PumpInfo>();
}
