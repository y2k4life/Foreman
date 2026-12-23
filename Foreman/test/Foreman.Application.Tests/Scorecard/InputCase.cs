namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// An input of a maker, the second link of the chain: its own stock and its own makers (only their rate and whether
/// they run; the chain is two links deep).
/// </summary>
public sealed class InputCase
{
    public required string Name { get; init; }

    /// <summary>Input taken for each unit made (Electronics: 2 Rubber for 12, so 1/6).</summary>
    public required double PerUnit { get; init; }

    public required double Start { get; init; }

    /// <summary>What the input's makers make in a game month while they run, by day.</summary>
    public required Func<int, double> Rate { get; init; }

    /// <summary>The input's makers run on that day; stopped, they make nothing.</summary>
    public Func<int, bool> Working { get; init; } = _ => true;

    /// <summary>The input reaches the maker on that day; when not, the maker starves with the input in stock.</summary>
    public Func<int, bool> Reachable { get; init; } = _ => true;
}
