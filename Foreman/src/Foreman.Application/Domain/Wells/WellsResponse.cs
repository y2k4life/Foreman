using System.Collections.Generic;

namespace Foreman.Application.Domain.Wells;

public sealed class WellsResponse
{
    public WeatherInfo? Weather { get; set; }

    public int? DepletedPumpSpeed { get; set; }

    public List<ReserveInfo> Reserves { get; set; } = new List<ReserveInfo>();
}
