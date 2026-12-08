namespace Foreman.Application.Domain.Power;

public class SimpleInfo
{
    public int Id { get; set; }

    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public bool Constructed { get; set; }
}
