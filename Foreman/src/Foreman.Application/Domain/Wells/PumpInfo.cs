namespace Foreman.Application.Domain.Wells;

public sealed class PumpInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public bool Constructed { get; set; }

    public bool Paused { get; set; }

    public double MaxPerMonth { get; set; }

    public double? WorkingLastMonth { get; set; }

    /// <summary>What it draws a month while it runs: last month's working share of the time not paused.</summary>
    public double? DrawPerMonth { get; set; }

    /// <summary>Time paused last month, in % of the month; WorkingLastMonth is % of the time not paused.</summary>
    public double? PausedLastMonth { get; set; }
}
