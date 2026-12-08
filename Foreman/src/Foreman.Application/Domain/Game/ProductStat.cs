using System.Collections.Generic;

namespace Foreman.Application.Domain.Game;

/// <summary>
/// One series of one product in <c>/api/v1/products/stats</c>. A level (stored) is written as one number, a flow
/// (produced, consumed...) as <c>[thisMonth, lastMonth, thisYear, lastYear, lifetime]</c>.
/// </summary>
public sealed class ProductStat
{
    public bool IsFlow { get; set; }

    public long Level { get; set; }

    public IReadOnlyList<long> Flow { get; set; } = [];
}
