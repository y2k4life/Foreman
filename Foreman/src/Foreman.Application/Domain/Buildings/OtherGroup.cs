namespace Foreman.Application.Domain.Buildings;

public sealed class OtherGroup
{
    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public int Count { get; set; }

    public int Constructed { get; set; }

    public int Paused { get; set; }
}
