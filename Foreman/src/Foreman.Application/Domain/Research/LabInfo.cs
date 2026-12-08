namespace Foreman.Application.Domain.Research;

public sealed class LabInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public int Tier { get; set; }

    public bool Constructed { get; set; }

    public bool Paused { get; set; }

    public string State { get; set; } = "";

    public string? Researching { get; set; }

    public double StepsPerMonth { get; set; }

    public double EfficiencyPct { get; set; }

    public LabTime? LastMonth { get; set; }
}
