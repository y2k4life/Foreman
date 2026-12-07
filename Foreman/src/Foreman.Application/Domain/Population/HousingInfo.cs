namespace Foreman.Application.Domain.Population;

public sealed class HousingInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public int Population { get; set; }

    public int Capacity { get; set; }
}
