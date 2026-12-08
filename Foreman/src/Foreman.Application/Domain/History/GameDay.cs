namespace Foreman.Application.Domain.History;

/// <summary>A date in the game's calendar, as the game shows it: year, month 1-12 and day 1-30.</summary>
public sealed class GameDay
{
    public int Year { get; set; }

    public int Month { get; set; }

    public int Day { get; set; }
}
