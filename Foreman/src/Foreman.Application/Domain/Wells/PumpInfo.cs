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

    public double? DrawPerMonth { get; set; }
}
