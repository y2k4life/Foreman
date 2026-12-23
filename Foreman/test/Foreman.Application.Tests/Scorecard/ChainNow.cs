namespace Foreman.Application.Tests.Scorecard;

/// <summary>One kind of maker as a reading sees it now: what the mod can read from the buildings.</summary>
public sealed class MakerNow
{
    public required string Name { get; init; }

    public required MakerState State { get; init; }

    /// <summary>Full output in a game month.</summary>
    public required double Rate { get; init; }

    public required bool Uncertain { get; init; }

    public required IReadOnlyList<InputNow> Inputs { get; init; }
}

/// <summary>An input as a reading sees it now: its stock and what its makers make.</summary>
public sealed class InputNow
{
    public required string Name { get; init; }

    public required double PerUnit { get; init; }

    public required double Stock { get; init; }

    /// <summary>What its makers make in a game month now: 0 when they are stopped.</summary>
    public required double Rate { get; init; }
}
