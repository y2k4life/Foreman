namespace Foreman.Application.Tests.Scorecard;

/// <summary>One method on one case at one speed: the scorecard's measures (see the private <c>vitals-design.md</c>).</summary>
public sealed class CaseScore
{
    public required string Case { get; init; }

    public required string Method { get; init; }

    public required double Speed { get; init; }

    public required int Readings { get; init; }

    /// <summary>Real minutes from the first scored reading to harm; null when harm never comes.</summary>
    public double? HarmMinutes { get; init; }

    /// <summary>Real minutes of warning needed: 10 to react plus the lead time at this speed. Only with harm.</summary>
    public double? RequiredMinutes { get; init; }

    /// <summary>Real minutes from the first Watch or Critical to harm.</summary>
    public double? FirstWarningMinutes { get; init; }

    /// <summary>Real minutes from the start of the last unbroken warning (no OK after it) to harm.</summary>
    public double? SteadyWarningMinutes { get; init; }

    /// <summary>Harm came without a steady warning at least <see cref="RequiredMinutes"/> before it.</summary>
    public bool Missed { get; init; }

    /// <summary>Real minutes from the cause (a stop, a pause) to harm: when less than <see cref="RequiredMinutes"/>, no method could warn in time.</summary>
    public double? CauseToHarmMinutes { get; init; }

    /// <summary>Real minutes from the cause to the steady warning (0 when it was already warning); null without a cause or a warning.</summary>
    public double? WarnedAfterCauseMinutes { get; init; }

    public required int CriticalReadings { get; init; }

    /// <summary>Critical readings with no harm within the critical horizon (red minutes plus lead time).</summary>
    public required int FalseCriticalReadings { get; init; }

    public double FalseAlarmShare => CriticalReadings == 0 ? 0 : (double)FalseCriticalReadings / CriticalReadings;

    public required int Changes { get; init; }

    /// <summary>Level changes per real hour of play.</summary>
    public required double FlickerPerHour { get; init; }

    /// <summary>How many readings showed each level: OK / Watch / Critical.</summary>
    public required string Levels { get; init; }
}
