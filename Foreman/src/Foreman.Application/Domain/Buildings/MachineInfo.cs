using System.Collections.Generic;

namespace Foreman.Application.Domain.Buildings;

public sealed class MachineInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public List<string> Recipes { get; set; } = new List<string>();

    public bool Constructed { get; set; }

    public bool Paused { get; set; }

    public string State { get; set; } = "";

    public Productivity? LastMonth { get; set; }

    public Productivity? LastYear { get; set; }

    /// <summary>Each of the last full months (up to 12), oldest first: the game's productivity history.</summary>
    public List<Productivity>? Months { get; set; }

    /// <summary>Each of the last full years (up to 12), oldest first.</summary>
    public List<Productivity>? Years { get; set; }
}
