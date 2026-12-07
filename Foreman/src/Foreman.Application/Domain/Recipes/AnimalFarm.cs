using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

/// <summary>An animal farm at full capacity: what it takes and gives per month.</summary>
public sealed class AnimalFarm
{
    public string Id { get; set; } = "";

    public string Animal { get; set; } = "";

    public int AnimalsCapacity { get; set; }

    public List<ProductQuantity> FullFarmInputsPerMonth { get; set; } = new List<ProductQuantity>();

    /// <summary>Includes the carcasses of the animals born beyond capacity.</summary>
    public List<ProductQuantity> FullFarmOutputsPerMonth { get; set; } = new List<ProductQuantity>();
}
