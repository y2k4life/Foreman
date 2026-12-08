using System.Collections.Generic;

namespace Foreman.Application.Domain.World;

public sealed class SiteInfo
{
    public int? Id { get; set; }

    public string Kind { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public string? Product { get; set; }

    public bool? Repaired { get; set; }

    public bool? BeingRepaired { get; set; }

    public int? RepairProgress { get; set; }

    public List<Amount>? RepairCost { get; set; }

    public int? Level { get; set; }

    public double? PerMonth { get; set; }

    public double? UnityPerMonth { get; set; }
}
