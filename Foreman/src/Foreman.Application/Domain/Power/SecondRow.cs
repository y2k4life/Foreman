namespace Foreman.Application.Domain.Power;

public sealed class SecondRow
{
    public int CapacityKw { get; set; }

    public int CapacityMinKw { get; set; }

    public int DemandKw { get; set; }

    public int DemandMaxKw { get; set; }

    public int ConsumedKw { get; set; }

    public int ShortTicks { get; set; }
}
