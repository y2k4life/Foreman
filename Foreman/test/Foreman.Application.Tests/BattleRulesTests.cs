using Foreman.Application.World;
using Xunit;

namespace Foreman.Application.Tests;

public class BattleRulesTests
{
    [Theory]
    [InlineData(300, 200, BattleOdds.Win)]
    [InlineData(250, 200, BattleOdds.Risky)]
    [InlineData(199, 200, BattleOdds.Stronger)]
    [InlineData(0, 200, BattleOdds.NoWeapons)]
    public void OddsByScore(double mine, double enemy, BattleOdds expected)
    {
        Assert.Equal(expected, BattleRules.OddsOf(mine, enemy));
    }

    [Fact]
    public void FullHullKeepsTheScore()
    {
        BattleVerdict verdict = BattleRules.VerdictOf(battleScore: 300, hp: 400, maxHp: 400, minOperableHp: 120, enemyScore: 200);

        Assert.Equal(BattleOdds.Win, verdict.Odds);
        Assert.Equal(300, verdict.ScoreNow);
        Assert.Equal(100, verdict.HpPercent);
        Assert.False(verdict.RepairChangesIt);
    }

    [Fact]
    public void LightDamageBarelyMovesIt()
    {
        // 20 HP missing is one point of score: 210 -> 209, still a win against 130.
        BattleVerdict verdict = BattleRules.VerdictOf(battleScore: 210, hp: 380, maxHp: 400, minOperableHp: 120, enemyScore: 130);

        Assert.Equal(209, verdict.ScoreNow);
        Assert.Equal(95, verdict.HpPercent);
        Assert.Equal(BattleOdds.Win, verdict.Odds);
        Assert.False(verdict.RepairChangesIt);
    }

    [Fact]
    public void DamageCanTurnAWinIntoRisky()
    {
        // 2,000 HP missing is 100 points: 300 -> 200, under 1.5 x 180 = 270 but over 180.
        BattleVerdict verdict = BattleRules.VerdictOf(battleScore: 300, hp: 2000, maxHp: 4000, minOperableHp: 1000, enemyScore: 180);

        Assert.Equal(200, verdict.ScoreNow);
        Assert.Equal(BattleOdds.Risky, verdict.Odds);
        Assert.Equal(BattleOdds.Win, verdict.Repaired);
        Assert.True(verdict.RepairChangesIt);
    }

    [Fact]
    public void BelowTheHpToSailThereIsNoFight()
    {
        BattleVerdict verdict = BattleRules.VerdictOf(battleScore: 300, hp: 100, maxHp: 400, minOperableHp: 120, enemyScore: 50);

        Assert.Equal(BattleOdds.CannotSail, verdict.Odds);
        Assert.Equal(BattleOdds.Win, verdict.Repaired);
        Assert.Equal(25, verdict.HpPercent);
    }

    [Fact]
    public void NoWeaponsStaysNoWeapons()
    {
        Assert.Equal(0, BattleRules.ScoreNow(battleScore: 0, hp: 100, maxHp: 400));
    }
}
