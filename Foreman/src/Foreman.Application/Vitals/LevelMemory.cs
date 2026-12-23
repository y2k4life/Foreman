using System;
using System.Collections.Generic;
using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>
/// Hysteresis for a level: worse shows at once; better shows only after it held for <c>holdMonths</c> game months
/// (the lead time: food 6, a crop's growth; others 1), and then at the worst level seen while it held. A harvest
/// landing then does not lift Critical to Watch until the next one is due. Kept by game day, not by reads, so the same
/// game read twice gives the same answer; a game day earlier than the last one seen (a save loaded) starts afresh.
/// </summary>
public sealed class LevelMemory
{
    private const int DaysPerMonth = 30;

    private readonly Dictionary<string, Entry> _entries = new Dictionary<string, Entry>();

    private int _lastDay = int.MinValue;

    /// <param name="key">What the level is for ("maintenance.Product_Virtual_MaintenanceT1").</param>
    /// <param name="gameDay">Days since the start of the game.</param>
    public VitalsLevel Hold(string key, VitalsLevel level, int gameDay, double holdMonths)
    {
        if (gameDay < _lastDay)
        {
            _entries.Clear();
        }

        _lastDay = gameDay;
        if (!_entries.TryGetValue(key, out Entry entry) || level >= entry.Shown)
        {
            _entries[key] = new Entry { Shown = level };
            return level;
        }

        if (entry.BetterSince is not int since)
        {
            entry.BetterSince = gameDay;
            entry.WorstSince = level;
            return entry.Shown;
        }

        if (level > entry.WorstSince)
        {
            entry.WorstSince = level;
        }

        if (gameDay - since >= (int)Math.Round(Math.Max(1, holdMonths) * DaysPerMonth))
        {
            entry.Shown = entry.WorstSince;
            entry.BetterSince = null;
        }

        return entry.Shown;
    }

    /// <summary>Forgets every level (a new game).</summary>
    public void Clear()
    {
        _entries.Clear();
        _lastDay = int.MinValue;
    }

    private sealed class Entry
    {
        public VitalsLevel Shown { get; set; }

        public int? BetterSince { get; set; }

        public VitalsLevel WorstSince { get; set; }
    }
}
