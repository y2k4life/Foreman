namespace Foreman.Application.Domain.Vitals;

/// <summary>
/// When a vitals row runs out at its trend, in game months and in real minutes at the speed the game runs. Yellow
/// under <see cref="VitalsThresholds.YellowMinutes"/>, red under <see cref="VitalsThresholds.RedMinutes"/>.
/// </summary>
public sealed class VitalsRunOut
{
    /// <summary>What is measured, e.g. "Maintenance I stock" or "power headroom on paper".</summary>
    public string Measure { get; set; } = "";

    /// <summary>Unit of <see cref="Now"/>: "units", "kW", "%", "people", "months".</summary>
    public string Unit { get; set; } = "";

    public double Now { get; set; }

    /// <summary>
    /// For a stock, made − used per game month now; for a level (headroom, room, health), how much it changes each
    /// game month.
    /// </summary>
    public double ChangePerMonth { get; set; }

    /// <summary>For a stock, how much made − used itself changes each game month (use climbing over flat making).</summary>
    public double SlopePerMonth { get; set; }

    /// <summary>The trend's slope is real, not noise (at least twice its standard error).</summary>
    public bool Significant { get; set; }

    /// <summary>What running out means: "empty", "0 kW", "0%".</summary>
    public string Line { get; set; } = "";

    /// <summary>Game months until the line at the trend; null when it is not heading there or not told yet.</summary>
    public double? GameMonthsLeft { get; set; }

    /// <summary><see cref="GameMonthsLeft"/> in real minutes at the speed used (1 game month = 1 minute at 1x).</summary>
    public double? RealMinutesLeft { get; set; }

    /// <summary>The level from the real minutes, after <see cref="MaxLevel"/>.</summary>
    public VitalsLevel Level { get; set; }

    /// <summary>The most this row's run-out can say (housing, boiler-only fuels and fertilizer inputs stop at watch).</summary>
    public VitalsLevel MaxLevel { get; set; }

    /// <summary>
    /// <c>trend</c> (fitted), <c>average</c> (a change 5 to 7 months ago: the average since then), <c>checking</c>
    /// (a jump for the better in the last 2 to 4 months, a fix: no level until it is confirmed), <c>shift</c> (a jump
    /// for the worse in the last 2 to 4 months: counted at once), <c>tooRecent</c> (under 8 months of history),
    /// <c>batches</c> (one month far above the rest: a delivery or a new source; waiting for more months), <c>holds</c> (not heading for the line), <c>now</c> (at
    /// the line already), <c>estimate</c> (the game's own months, such as months of food, when nothing is made),
    /// <c>gap</c> (food: the stock over what is eaten beyond what is made) or <c>chain</c> (from the makers' state now and
    /// their inputs: Foreman.Application/Vitals/ChainRules.cs).
    /// </summary>
    public string State { get; set; } = "";

    /// <summary>Game months the trend was fitted on (since the last change).</summary>
    public int BasedOnMonths { get; set; }

    public int? ChangedMonthsAgo { get; set; }

    /// <summary>For a chain run-out that counts down: the input up the chain where the shortage starts, when it is not the stock itself.</summary>
    public string? StartsAt { get; set; }

    /// <summary>One line for people, real time first.</summary>
    public string Text { get; set; } = "";
}
