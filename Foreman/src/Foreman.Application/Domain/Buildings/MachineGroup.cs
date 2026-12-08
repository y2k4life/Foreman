using System.Collections.Generic;

namespace Foreman.Application.Domain.Buildings;

public sealed class MachineGroup
{
    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public List<string> Recipes { get; set; } = new List<string>();

    public int Count { get; set; }

    public int Constructed { get; set; }

    public int Paused { get; set; }

    public Dictionary<string, int> States { get; set; } = new Dictionary<string, int>();

    public Productivity? LastMonth { get; set; }

    public Productivity? LastYear { get; set; }
}
