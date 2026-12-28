namespace Foreman.Advisor.Tests;

/// <summary>check_base's building lines name an input's state the way its RUNNING OUT section judged it.</summary>
public class BaseCheckTests
{
    [Fact]
    public void ShortByTheTotalsWithTheTrendHoldingIsInStock()
    {
        // A Sandbox base (2026-12-27): Water 24000 stored, its tanks full, short by the totals, not in RUNNING OUT.
        Assert.Equal("in stock", BaseCheck.InputState(24000, isShort: true, runningOut: false));
    }

    [Theory]
    [InlineData(500, true, true, "running out")]
    [InlineData(0, true, true, "EMPTY")]
    [InlineData(0, false, false, "none stored")]
    [InlineData(500, false, false, "in stock")]
    public void EachStateHasOneWord(double stored, bool isShort, bool runningOut, string word)
    {
        Assert.Equal(word, BaseCheck.InputState(stored, isShort, runningOut));
    }
}
