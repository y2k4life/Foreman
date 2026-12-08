using System.Collections.Generic;

namespace Foreman.Application.Domain.Ships;

public sealed class ShipInfo
{
    public int Id { get; set; }

    public string Name { get; set; } = "";

    public string? Title { get; set; }

    public int? DepotId { get; set; }

    public string Job { get; set; } = "";

    public string? Contract { get; set; }

    public string? Status { get; set; }

    public bool Paused { get; set; }

    public bool AtWorld { get; set; }

    public bool Docked { get; set; }

    public double? WorldMonthsLeft { get; set; }

    public double? RoundTripMonths { get; set; }

    public bool FuelSaver { get; set; }

    public FuelInfo Fuel { get; set; } = new FuelInfo();

    public List<CargoInfo> Cargo { get; set; } = new List<CargoInfo>();
}
