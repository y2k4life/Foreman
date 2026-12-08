namespace Foreman.Application.Domain.Ships;

public sealed class CargoInfo
{
    public string? Product { get; set; }

    public int Quantity { get; set; }

    public int Capacity { get; set; }
}
