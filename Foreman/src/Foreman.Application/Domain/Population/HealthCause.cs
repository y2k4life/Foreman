namespace Foreman.Application.Domain.Population;

public sealed class HealthCause
{
    public string Category { get; set; } = "";

    public string Name { get; set; } = "";

    public double Change { get; set; }

    public double Max { get; set; }
}
