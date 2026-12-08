namespace Foreman.Application.Domain.Ships;

public sealed class DepotInfo
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public bool Constructed { get; set; }

    public int? ShipId { get; set; }

    public string? Contract { get; set; }

    public int Slots { get; set; }

    public int Modules { get; set; }

    public FuelInfo Fuel { get; set; } = new FuelInfo();
}
