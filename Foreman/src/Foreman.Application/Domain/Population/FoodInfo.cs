namespace Foreman.Application.Domain.Population;

public sealed class FoodInfo
{
    public string Product { get; set; } = "";

    public string Name { get; set; } = "";

    public string Category { get; set; } = "";

    public double PerMonth { get; set; }

    public int Stored { get; set; }

    public int Capacity { get; set; }

    public bool Satisfied { get; set; }
}
