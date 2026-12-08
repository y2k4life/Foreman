namespace Foreman.Application.Domain.Ships;

public sealed class MineInfo
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public string Product { get; set; } = "";

    public bool Repaired { get; set; }

    public bool Paused { get; set; }

    public string State { get; set; } = "";

    public int Level { get; set; }

    public int ProductionStep { get; set; }

    public int MaxProductionSteps { get; set; }

    public double PerMonth { get; set; }

    public int PenaltyPercent { get; set; }

    public int Stock { get; set; }

    public int StockCapacity { get; set; }

    public int? ReserveLeft { get; set; }

    public double UnityPerMonth { get; set; }
}
