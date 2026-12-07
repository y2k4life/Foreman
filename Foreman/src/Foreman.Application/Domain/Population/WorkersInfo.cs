namespace Foreman.Application.Domain.Population;

public sealed class WorkersInfo
{
    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public int Count { get; set; }

    public int Needed { get; set; }

    public int Assigned { get; set; }
}
