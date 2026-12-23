namespace Foreman.Application.Tests.Scorecard;

/// <summary>The makers of a stock, one kind of building (the first link of the chain).</summary>
public sealed class MakerCase
{
    public required string Name { get; init; }

    /// <summary>What they make on a day while working with every input, before room is checked.</summary>
    public required Func<int, double> Made { get; init; }

    /// <summary>Their full output in a game month, as the game states it (recipe rate, a farm's yield estimate).</summary>
    public required double Rate { get; init; }

    /// <summary>What the player left them at: <see cref="MakerState.Working"/> or <see cref="MakerState.Stopped"/>.</summary>
    public Func<int, MakerState> State { get; init; } = _ => MakerState.Working;

    /// <summary>The output depends on the weather (a rain-fed farm).</summary>
    public bool Uncertain { get; init; }

    public IReadOnlyList<InputCase> Inputs { get; init; } = [];
}
