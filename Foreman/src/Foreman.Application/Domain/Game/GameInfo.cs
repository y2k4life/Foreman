namespace Foreman.Application.Domain.Game;

/// <summary>The answer of the game's <c>/api/v1/game-info</c>.</summary>
public sealed class GameInfo
{
    /// <summary>Game date, <c>year-month-day</c>.</summary>
    public string Date { get; set; } = "";

    public long Tick { get; set; }

    public bool IsPaused { get; set; }

    public int Speed { get; set; }
}
