namespace Foreman.Application.Domain.Vitals;

/// <summary>The stock that takes up the gap between what a demand's providers make and what is used.</summary>
public sealed class VitalsStock
{
    public string Product { get; set; } = "";

    public string Name { get; set; } = "";

    public double Now { get; set; }

    /// <summary>Null when the stock has no one place with a size (food over markets and storages).</summary>
    public double? Capacity { get; set; }

    /// <summary>How the game puts it, when there is no capacity: "16 months of food".</summary>
    public string? Text { get; set; }

    public VitalsLevel Level { get; set; }

    public double? RealMinutesLeft { get; set; }
}
