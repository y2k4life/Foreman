using System.Collections.Generic;

namespace Foreman.Application.Domain.History;

/// <summary>The answer of <c>/api/v1/mod/foreman/history</c>: the game's own statistics over time.</summary>
public sealed class HistoryResponse
{
    public string Note { get; } =
        "Each series is oldest first and ends with the last full period before 'now' (all series end at the same period, "
        + "a series that started later is shorter). Monthly values are per game month (1 month = 1 minute).";

    /// <summary><c>days</c>, <c>months</c> or <c>years</c>.</summary>
    public string Range { get; set; } = "";

    /// <summary>Today's game date; the newest value is the day, month or year before it.</summary>
    public GameDay Now { get; set; } = new GameDay();

    public List<HistorySeries> Series { get; set; } = new List<HistorySeries>();
}
