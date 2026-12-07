using System.Collections.Generic;

namespace Foreman.Application.Domain.Power;

public sealed class BoilerInfo : SimpleInfo
{
    public List<string> Recipes { get; set; } = new List<string>();

    public bool Paused { get; set; }

    public string State { get; set; } = "";

    public Productivity? LastMonth { get; set; }
}
