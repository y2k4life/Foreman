namespace Foreman.Application.Domain.Power;

public sealed class GridNow
{
    public int CapacityKw { get; set; }

    public int MaxCapacityKw { get; set; }

    public int DemandKw { get; set; }

    public int ConsumedKw { get; set; }

    public int GeneratedKw { get; set; }

    public int WastedKw { get; set; }

    public int SurplusDemandKw { get; set; }

    public int Generators { get; set; }

    public int Consumers { get; set; }

    public GridMonth? LastMonth { get; set; }
}
