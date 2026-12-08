using System;
using Foreman.Application.Http;
using Foreman.Application.Json;
using Mafi.Core.WebApi;

namespace Foreman;

/// <summary>
/// How every route answers: its response model written as UTF-8 JSON by the Foreman JSON writer (the source generated
/// <see cref="ForemanJson"/>: camelCase names and enum values, dictionary keys as they are, nulls left out), sent as
/// bytes with a <c>Server-Timing</c> header.
/// </summary>
internal static class RouteJson
{
    /// <summary>The content type of every JSON answer, the same as <see cref="WebRouteResponse.Json"/> sends.</summary>
    public const string ContentType = "application/json; charset=utf-8";

    // One writer per thread, kept: its buffer grows to the largest answer once and is then reused. Per thread
    // because routes run on the Sim stage today and may run on a worker later.
    [ThreadStatic]
    private static JsonByteWriter s_writer;

    /// <summary>
    /// Writes a response model (one of the <see cref="ForemanJson"/> roots) as UTF-8 JSON bytes, with this
    /// thread's kept writer.
    /// </summary>
    public static byte[] Write(object value)
    {
        JsonByteWriter writer = s_writer ??= new JsonByteWriter();
        writer.Reset();
        if (!ForemanJson.TryWrite(writer, value))
        {
            throw new InvalidOperationException(
                $"{value.GetType().FullName} is not one of the [JsonWriterRoots] types of ForemanJson.");
        }

        return writer.ToArray();
    }

    /// <summary>
    /// A JSON response of the value written by <see cref="Write"/>, with a <c>Server-Timing</c> header: collect is the
    /// time since the handler started <paramref name="timer"/> (its first line), write the time to write the JSON.
    /// </summary>
    public static WebRouteResponse Response(object value, RouteTimer timer)
    {
        double collect = timer.ElapsedMilliseconds;
        RouteTimer write = RouteTimer.Start();
        byte[] json = Write(value);
        return Timed(WebRouteResponse.Bytes(ContentType, json), collect, write.ElapsedMilliseconds);
    }

    /// <summary>A JSON response of bytes written earlier (a cached answer): write is 0.</summary>
    public static WebRouteResponse Cached(byte[] json, RouteTimer timer) =>
        Timed(WebRouteResponse.Bytes(ContentType, json), timer.ElapsedMilliseconds, 0);

    /// <summary>Adds the <c>Server-Timing</c> header to a response.</summary>
    public static WebRouteResponse Timed(WebRouteResponse response, double collectMilliseconds, double writeMilliseconds) =>
        response.WithHeader(ServerTiming.HeaderName, ServerTiming.Format(collectMilliseconds, writeMilliseconds));
}
