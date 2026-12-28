namespace Foreman.Application.Domain.Vitals;

/// <summary>One step up a supply's chain: a product or a building.</summary>
public sealed class VitalsChainStep
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public VitalsChainKind Kind { get; set; }
}
