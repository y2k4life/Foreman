namespace Foreman.Application.Vitals;

/// <summary>Makers of a product placed but not built yet: one kind of building, how many, and each one's full rate.</summary>
public sealed class PlacedMakers
{
    public PlacedMakers(string building, string name, int count, double perMonthEach)
    {
        Building = building;
        Name = name;
        Count = count;
        PerMonthEach = perMonthEach;
    }

    public string Building { get; }

    public string Name { get; }

    public int Count { get; }

    /// <summary>What one makes a game month at full rate once built.</summary>
    public double PerMonthEach { get; }
}
