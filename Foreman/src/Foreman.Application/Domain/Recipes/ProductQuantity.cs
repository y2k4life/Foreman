namespace Foreman.Application.Domain.Recipes;

/// <summary>An amount of one product.</summary>
public sealed class ProductQuantity
{
    public string Product { get; set; } = "";

    public double Quantity { get; set; }
}
