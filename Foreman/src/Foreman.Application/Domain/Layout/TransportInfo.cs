using System.Collections.Generic;

namespace Foreman.Application.Domain.Layout;

public sealed class TransportInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public bool Constructed { get; set; }

    public int Length { get; set; }

    public List<int[]> Pivots { get; set; } = new List<int[]>();
}
