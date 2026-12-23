namespace Foreman.Application.Tests.Scorecard;

/// <summary>What a maker is doing on a day, as the game shows it on the building.</summary>
public enum MakerState
{
    /// <summary>Making, or ready to make (a farm growing, a depot between batches).</summary>
    Working,

    /// <summary>Its output does not fit (a backlog): it starts again when there is room.</summary>
    WaitingForRoom,

    /// <summary>An input is missing: gone, or not delivered.</summary>
    Starved,

    /// <summary>Paused, no power, no workers or broken: nothing until someone acts.</summary>
    Stopped,
}
