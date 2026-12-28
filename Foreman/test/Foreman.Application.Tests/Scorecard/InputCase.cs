namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// An input of a maker, the next link of the chain: its own stock, its own makers (their rate and whether they run),
/// what else draws on it, and the inputs its makers run on in turn (Iron for Mechanical Parts), as deep as a case needs.
/// </summary>
public sealed class InputCase
{
    public required string Name { get; init; }

    /// <summary>Input taken for each unit made (Electronics: 2 Rubber for 12, so 1/6).</summary>
    public required double PerUnit { get; init; }

    public required double Start { get; init; }

    /// <summary>The most its storage holds: its makers wait for room above it (unlimited by default).</summary>
    public double Capacity { get; init; } = double.MaxValue;

    /// <summary>What the input's makers make in a game month while they run, by day.</summary>
    public required Func<int, double> Rate { get; init; }

    /// <summary>The input's makers run on that day; stopped, they make nothing.</summary>
    public Func<int, bool> Working { get; init; } = _ => true;

    /// <summary>The input reaches the maker on that day; when not, the maker starves with the input in stock.</summary>
    public Func<int, bool> Reachable { get; init; } = _ => true;

    /// <summary>What the other users of it take in a game month (construction, other machines), by day.</summary>
    public Func<int, double> OtherUse { get; init; } = _ => 0;

    /// <summary>What its makers run on, each with its amount per unit of this input: the link after this one.</summary>
    public IReadOnlyList<InputCase> Inputs { get; init; } = [];
}
