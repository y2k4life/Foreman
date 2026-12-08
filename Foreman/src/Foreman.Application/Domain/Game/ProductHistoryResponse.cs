using System.Collections.Generic;

namespace Foreman.Application.Domain.Game;

/// <summary>
/// The answer of the game's <c>/api/v1/products/history</c>: per product id and series, one value per period,
/// oldest first. The last value is the period in progress; null where the game had not recorded anything yet.
/// </summary>
public sealed class ProductHistoryResponse
{
    public string Date { get; set; } = "";

    public long Tick { get; set; }

    public string Resolution { get; set; } = "";

    public string Start { get; set; } = "";

    public Dictionary<string, Dictionary<string, List<long?>>> Products { get; set; } = [];

    public List<string> UnknownIds { get; set; } = [];
}
