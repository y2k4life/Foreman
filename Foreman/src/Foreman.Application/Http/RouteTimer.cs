using System.Diagnostics;

namespace Foreman.Application.Http;

/// <summary>
/// Times part of a route on the high-resolution clock without allocating: a route handler starts one on its first
/// line, and the response helper reads it for the <c>Server-Timing</c> header.
/// </summary>
public readonly struct RouteTimer
{
    private readonly long _start;

    private RouteTimer(long start)
    {
        _start = start;
    }

    /// <summary>Milliseconds since <see cref="Start"/>.</summary>
    public double ElapsedMilliseconds => (Stopwatch.GetTimestamp() - _start) * 1000.0 / Stopwatch.Frequency;

    public static RouteTimer Start() => new RouteTimer(Stopwatch.GetTimestamp());
}
