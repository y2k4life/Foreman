using System;

namespace Foreman.Application.World;

/// <summary>How a fight against a known enemy looks, by battle score; the thresholds live_world and World share.</summary>
public enum BattleOdds
{
    /// <summary>At least 1.5 times the enemy's score.</summary>
    Win,

    /// <summary>At least the enemy's score.</summary>
    Risky,

    /// <summary>Under the enemy's score.</summary>
    Stronger,

    /// <summary>The ship has no weapons (score 0).</summary>
    NoWeapons,

    /// <summary>Below the HP it needs to leave: no fight until it is repaired.</summary>
    CannotSail,
}

/// <summary>The verdict for one enemy, with the ship as it is now and as it would be repaired.</summary>
public sealed class BattleVerdict
{
    public BattleVerdict(BattleOdds odds, BattleOdds repaired, double scoreNow, double hpPercent)
    {
        Odds = odds;
        Repaired = repaired;
        ScoreNow = scoreNow;
        HpPercent = hpPercent;
    }

    /// <summary>With the ship as it is now.</summary>
    public BattleOdds Odds { get; }

    /// <summary>With a full hull: differs from <see cref="Odds"/> only when the damage changes it.</summary>
    public BattleOdds Repaired { get; }

    /// <summary>The battle score with the HP missing taken off.</summary>
    public double ScoreNow { get; }

    /// <summary>The hull's HP as a share of its max, 0-100.</summary>
    public double HpPercent { get; }

    /// <summary>Whether repairing first changes the verdict.</summary>
    public bool RepairChangesIt => Odds != Repaired;
}

/// <summary>
/// The game's battle score is built from the ship's parts at full HP, so a damaged ship scores as a new one
/// (<c>FleetEntity.GetBattleScore</c>, <c>coi-src/notes/fleet.md</c>). HP counts in it as HP ÷ 20, so the score now is
/// the score less the missing HP ÷ 20; below <c>MinOperableHp</c> the ship cannot leave at all.
/// </summary>
public static class BattleRules
{
    /// <summary>HP per point of battle score (<c>FleetEntityStats.GetBattleScore</c>).</summary>
    public const double HpPerScorePoint = 20;

    public static BattleOdds OddsOf(double myScore, double enemyScore)
    {
        if (myScore <= 0)
        {
            return BattleOdds.NoWeapons;
        }

        return myScore >= enemyScore * 1.5 ? BattleOdds.Win : myScore >= enemyScore ? BattleOdds.Risky : BattleOdds.Stronger;
    }

    /// <summary>The battle score with the ship's current damage: the missing HP ÷ 20 taken off.</summary>
    public static double ScoreNow(double battleScore, double hp, double maxHp)
    {
        double missing = Math.Max(0, maxHp - hp);
        return battleScore <= 0 ? 0 : Math.Max(0, battleScore - (missing / HpPerScorePoint));
    }

    public static BattleVerdict VerdictOf(double battleScore, double hp, double maxHp, double minOperableHp, double enemyScore)
    {
        double percent = maxHp > 0 ? Math.Round(100 * Math.Min(hp, maxHp) / maxHp) : 100;
        BattleOdds repaired = OddsOf(battleScore, enemyScore);
        double now = ScoreNow(battleScore, hp, maxHp);
        BattleOdds odds = hp < minOperableHp ? BattleOdds.CannotSail : OddsOf(now, enemyScore);
        return new BattleVerdict(odds, repaired, now, percent);
    }
}
