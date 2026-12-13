using System;
using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>
/// What turns game months into a level: the speed the game runs at (1 game month = 1 minute of play at 1x) and the real
/// minutes that make a run-out yellow or red (<see cref="VitalsSettings"/>).
/// </summary>
public sealed class RunOutClock
{
    /// <summary>The slowest speed counted, so a game that barely runs does not give endless minutes.</summary>
    private const double MinSpeed = 0.1;

    public RunOutClock(double speed, VitalsSettings settings)
    {
        Speed = speed;
        Settings = settings;
    }

    /// <summary>The speed the real minutes are counted at.</summary>
    public double Speed { get; }

    /// <summary>The yellow and red minutes.</summary>
    public VitalsSettings Settings { get; }

    /// <summary>At <paramref name="speed"/> with the default minutes (60 / 30).</summary>
    public static RunOutClock At(double speed) => new RunOutClock(speed, VitalsSettings.Default);

    /// <summary>Game months as real minutes at <see cref="Speed"/>.</summary>
    public double RealMinutes(double gameMonths) => gameMonths / Math.Max(Speed, MinSpeed);

    /// <summary>The level for real minutes left, no worse than <paramref name="max"/>.</summary>
    public VitalsLevel LevelOf(double? realMinutes, VitalsLevel max)
    {
        VitalsLevel level = realMinutes is not double minutes ? VitalsLevel.Ok
            : minutes < Settings.RedMinutes ? VitalsLevel.Critical
            : minutes < Settings.YellowMinutes ? VitalsLevel.Watch
            : VitalsLevel.Ok;
        return level > max ? max : level;
    }
}
