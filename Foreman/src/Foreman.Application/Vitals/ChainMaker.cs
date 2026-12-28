using System.Collections.Generic;

namespace Foreman.Application.Vitals;

/// <summary>What a maker can do now, for the chain run-out.</summary>
public enum ChainMakerState
{
    /// <summary>Working, or waiting for room for the very product (a backlog): it makes at full rate when it can.</summary>
    Making,

    /// <summary>Paused, no workers, no power, broken, ...: nothing until someone acts.</summary>
    Stopped,

    /// <summary>Short of an input: gone, or not delivered.</summary>
    Starved,
}

/// <summary>A maker of a stock as it is now: the first link of the chain (<see cref="ChainRules"/>).</summary>
public sealed class ChainMaker
{
    public ChainMaker(string name, ChainMakerState state, double perMonth, bool uncertain = false, IReadOnlyList<ChainUse>? inputs = null,
        bool observed = false, double? workedShare = null)
    {
        WorkedShare = workedShare;
        Name = name;
        State = state;
        PerMonth = perMonth;
        Uncertain = uncertain;
        Inputs = inputs ?? new List<ChainUse>();
        Observed = observed;
    }

    /// <summary>
    /// Its rate is what it made lately (an excavator, the game's flow records), not what it could: when it works on
    /// demand (it waits while the stock is full), that is the use, not its limit.
    /// </summary>
    public bool Observed { get; }

    /// <summary>
    /// The share of last month it worked (0 to 1); null when not known (paused, not a machine). A maker that switches on
    /// and off (blocked, then starved, then working) is judged by it, not by its state this second.
    /// </summary>
    public double? WorkedShare { get; }

    public string Name { get; }

    public ChainMakerState State { get; }

    /// <summary>Its full output a game month (recipe rate, a farm's yield estimate).</summary>
    public double PerMonth { get; }

    /// <summary>Its output depends on the weather (a rain-fed farm): counted only when it is the hopeful answer.</summary>
    public bool Uncertain { get; }

    /// <summary>What it takes in, each with the amount per unit it makes. Makers may share one input.</summary>
    public IReadOnlyList<ChainUse> Inputs { get; }
}

/// <summary>
/// An input of a maker, the second link of the chain: its stock and what comes in for these makers a game month now.
/// One object per product: makers that share it share its stock.
/// </summary>
public sealed class ChainInput
{
    public ChainInput(string name, double stock, double perMonth, double othersPerMonth = 0, IReadOnlyList<ChainUse>? inputs = null)
    {
        Name = name;
        Stock = stock;
        PerMonth = perMonth;
        OthersPerMonth = othersPerMonth;
        Inputs = inputs ?? new List<ChainUse>();
    }

    public string Name { get; }

    public double Stock { get; }

    /// <summary>
    /// What its makers make a game month now; 0 when they are stopped. Without <see cref="OthersPerMonth"/> it is what
    /// they make for these makers (after its other uses).
    /// </summary>
    public double PerMonth { get; }

    /// <summary>What its other users take a game month: taken from its stock before these makers draw on it.</summary>
    public double OthersPerMonth { get; }

    /// <summary>What its own makers run on, each per unit of it: the next link up the chain (one judgment per chain).</summary>
    public IReadOnlyList<ChainUse> Inputs { get; }
}

/// <summary>An input as one maker takes it: the input and how much of it one unit made takes.</summary>
public sealed class ChainUse
{
    public ChainUse(ChainInput input, double perUnit)
    {
        Input = input;
        PerUnit = perUnit;
    }

    public ChainInput Input { get; }

    public double PerUnit { get; }
}
