namespace Foreman.Application.Domain.Power;

public sealed class ProducerInfo
{
    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public int Count { get; set; }

    public int ProducedKw { get; set; }

    public int WastedKw { get; set; }

    public int CapacityKw { get; set; }

    public int LastMonthKw { get; set; }
}
