namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// One synthetic stock with a known answer: what is used and made each game day, and when harm starts. The simulator
/// runs it day by day (30 days a game month) and writes the records the game keeps, so a method can be judged against
/// what really happened next. See the private <c>vitals-design.md</c>.
/// </summary>
public sealed class StockCase
{
    public required string Name { get; init; }

    /// <summary>Food, Fuel or Maintenance: which row of the design table the lead time and harm point come from.</summary>
    public required string Kind { get; init; }

    /// <summary>Game months simulated, warm-up included.</summary>
    public int Months { get; init; } = 120;

    /// <summary>Game months of history before the first reading is scored (the vitals read the last 24).</summary>
    public int WarmUpMonths { get; init; } = 24;

    public required double Start { get; init; }

    /// <summary>The most the stock holds (a pool, the storages); unlimited by default.</summary>
    public double Capacity { get; init; } = double.MaxValue;

    /// <summary>What is taken (and recorded as used) on a game day, by day index from 0.</summary>
    public required Func<int, double> Used { get; init; }

    /// <summary>What the makers would make on a game day, before room is checked; used when there are no <see cref="Makers"/>.</summary>
    public Func<int, double> Made { get; init; } = _ => 0;

    /// <summary>The makers as a chain: their state and inputs each day. When set, what is made comes from them.</summary>
    public IReadOnlyList<MakerCase>? Makers { get; init; }

    /// <summary>The users can reach the stock on that day; when not (markets paused), use is not met with the stock full.</summary>
    public Func<int, bool> Reaches { get; init; } = _ => true;

    /// <summary>The day the cause happened (a stop, a pause), for cases with one: how soon a method saw it.</summary>
    public int? CauseDay { get; init; }

    /// <summary>
    /// Makers wait for room for their whole output (depots, a distiller into full storage): a day's output that does
    /// not fit is not made at all. Otherwise what does not fit is lost.
    /// </summary>
    public bool WaitsForRoom { get; init; }

    /// <summary>Game months from the stock going empty to harm (maintenance: buildings still hold their own points).</summary>
    public double HarmAfterEmptyMonths { get; init; }

    /// <summary>Game months from a fix to supply being back (food: a crop has to grow).</summary>
    public double LeadMonths { get; init; }
}
