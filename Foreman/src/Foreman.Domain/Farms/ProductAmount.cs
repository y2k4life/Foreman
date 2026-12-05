namespace Foreman.Domain.Farms;

public sealed class ProductAmount
{
    public string Product { get; set; } = "";

    public int Quantity { get; set; }

    public int? Capacity { get; set; }
}
