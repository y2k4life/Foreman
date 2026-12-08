using System.Globalization;

namespace Foreman.Application.Http;

/// <summary>
/// The value of the standard <c>Server-Timing</c> response header: <c>collect;dur=4.20, write;dur=0.80</c>, in
/// milliseconds. collect = reading the game state, write = turning it into JSON. The game's web server silently drops
/// a header whose value is not printable ASCII, so numbers are always written with the invariant culture.
/// </summary>
public static class ServerTiming
{
    public const string HeaderName = "Server-Timing";

    public static string Format(double collectMilliseconds, double writeMilliseconds) =>
        string.Format(CultureInfo.InvariantCulture, "collect;dur={0:0.00}, write;dur={1:0.00}",
            collectMilliseconds, writeMilliseconds);
}
