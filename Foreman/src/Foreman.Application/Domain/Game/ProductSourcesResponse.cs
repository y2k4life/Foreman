using System.Collections.Generic;

namespace Foreman.Application.Domain.Game;

/// <summary>The answer of the game's <c>/api/v1/products/sources</c>.</summary>
public sealed class ProductSourcesResponse
{
    public string Date { get; set; } = "";

    public string Period { get; set; } = "";

    public Dictionary<string, ProductSources> Products { get; set; } = [];

    /// <summary>Display names of the ids in the rows (machines, recipes, entities).</summary>
    public Dictionary<string, string> Names { get; set; } = [];

    public List<string> UnknownIds { get; set; } = [];
}
