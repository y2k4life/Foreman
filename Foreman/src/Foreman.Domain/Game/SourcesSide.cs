using System.Collections.Generic;

namespace Foreman.Domain.Game;

/// <summary>Where a product came from, or where it went, in a period.</summary>
public sealed class SourcesSide
{
    public long Total { get; set; }

    public List<SourceRow> Rows { get; set; } = [];
}
