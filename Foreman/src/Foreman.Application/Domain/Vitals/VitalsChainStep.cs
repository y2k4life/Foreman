using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>One step up a supply's chain: a product or a building.</summary>
public sealed class VitalsChainStep
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public VitalsChainKind Kind { get; set; }

    /// <summary>Its buildings (for a product: the ones making it), for Show on map.</summary>
    public List<VitalsEntity>? Entities { get; set; }
}
