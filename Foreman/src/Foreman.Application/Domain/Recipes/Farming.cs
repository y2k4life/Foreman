using System.Collections.Generic;

namespace Foreman.Application.Domain.Recipes;

public sealed class Farming
{
    public List<FarmCrop> FarmCrops { get; set; } = new List<FarmCrop>();

    public List<AnimalFarm> AnimalFarms { get; set; } = new List<AnimalFarm>();
}
