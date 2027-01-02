namespace Foreman.Application.Domain.World;

/// <summary>A route on the world map between two locations, both revealed (the game draws no other).</summary>
public sealed class WorldRoute
{
    public int From { get; set; }

    public int To { get; set; }
}
