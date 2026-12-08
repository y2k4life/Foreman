using System.Collections.Generic;

namespace Foreman.Application.Domain.Farms;

public sealed class FarmsResponse
{
    public string Note { get; set; } = "times in game months (30 days); growth and fertility in %";

    public List<FarmInfo> Farms { get; set; } = new List<FarmInfo>();
}
