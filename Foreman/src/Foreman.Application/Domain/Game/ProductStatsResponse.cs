using System.Collections.Generic;

namespace Foreman.Application.Domain.Game;

/// <summary>The answer of the game's <c>/api/v1/products/stats</c>: per product id, per series asked for.</summary>
public sealed class ProductStatsResponse
{
    public string Date { get; set; } = "";

    public long Tick { get; set; }

    public Dictionary<string, Dictionary<string, ProductStat>> Products { get; set; } = [];

    public List<string> UnknownIds { get; set; } = [];
}
