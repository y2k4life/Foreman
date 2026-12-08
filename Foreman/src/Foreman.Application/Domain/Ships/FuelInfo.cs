namespace Foreman.Application.Domain.Ships;

public sealed class FuelInfo
{
    public string? Product { get; set; }

    public int Quantity { get; set; }

    public int Capacity { get; set; }

    public int? PerJourney { get; set; }
}
