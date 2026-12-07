namespace Foreman.Application.Domain.Power;

public sealed class ConsumerInfo
{
    public string Building { get; set; } = "";

    public string Name { get; set; } = "";

    public int Count { get; set; }

    public int ConsumedKw { get; set; }

    public int DemandKw { get; set; }

    public int MaxKw { get; set; }

    public int LastMonthKw { get; set; }
}
