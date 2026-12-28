using Foreman.Application.Vitals;
using Xunit;

namespace Foreman.Application.Tests;

public class FlowRulesTests
{
    [Theory]
    // Steam (high) in normal-play: 24 in the pipes, the game cannot store it.
    [InlineData(false, 24, true)]
    [InlineData(false, 0, true)]
    // Light oil fed by pipe to the boilers: none stored.
    [InlineData(true, 0, true)]
    // Diesel in storage: a stock, with its run-out.
    [InlineData(true, 1204, false)]
    public void WhatTheGameCannotStoreOrNoneStoredIsAFlow(bool storable, double stored, bool flow)
    {
        Assert.Equal(flow, FlowRules.IsFlow(storable, stored));
    }

    [Theory]
    // Light oil piped to the boilers, none stored: made what was used.
    [InlineData(true, true, 69, 69, 820, 830, true)]
    // Last month short by more than 5%.
    [InlineData(true, true, 60, 69, 820, 830, false)]
    // The month kept up but the year did not.
    [InlineData(true, true, 69, 69, 700, 830, false)]
    // Nothing uses it.
    [InlineData(true, false, 0, 0, 0, 0, true)]
    // Steam in game (normal-play, 2026-12-27): made 48, used 53, the rest from the pipes; not short here.
    [InlineData(false, true, 48, 53, 700, 720, true)]
    public void MakersKeepUpWhenTheyCoverTheUse(bool storable, bool used, double made, double usedMonth, double yearMade, double yearUsed, bool keepsUp)
    {
        Assert.Equal(keepsUp, FlowRules.KeepsUp(storable, used, made, usedMonth, yearMade, yearUsed));
    }
}
