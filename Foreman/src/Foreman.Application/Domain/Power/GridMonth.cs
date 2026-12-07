namespace Foreman.Application.Domain.Power;

public sealed class GridMonth
{
    public int GeneratedKw { get; set; }

    public int ConsumedKw { get; set; }

    public int CapacityKw { get; set; }
}
