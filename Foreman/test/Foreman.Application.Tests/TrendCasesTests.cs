using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Foreman.Application.Trends;
using Xunit;

namespace Foreman.Application.Tests;

/// <summary>
/// Checks <see cref="Trend"/> against the shared cases in <c>shared/trend-cases.json</c>, which the dashboard's port
/// (<c>Foreman.Dashboard/src/lib/coi/trend.ts</c>) is checked against too. Run with UPDATE_TREND_CASES=1 to write
/// this implementation's results into the file as the new expected values (after a deliberate change to the method).
/// The JSON keys keep their first names ("minutesToEmpty", "changedMinutesAgo"): trend.ts reads them, and one point is
/// one game month, which is a minute of play at 1x.
/// </summary>
public sealed class TrendCasesTests
{
    private const double Tolerance = 1e-6;

    private static string CasesPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "shared", "trend-cases.json");
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new FileNotFoundException("shared/trend-cases.json not found above " + AppContext.BaseDirectory);
    }

    private static double[] Series(JsonNode? node) => node is JsonArray a ? a.Select(x => x!.GetValue<double>()).ToArray() : [];

    /// <summary>The fields both implementations must agree on, in the shape of the JSON.</summary>
    public static JsonObject Result(Trend? t, double storedNow)
    {
        if (t == null)
        {
            return new JsonObject { ["none"] = true };
        }

        return new JsonObject
        {
            ["n"] = t.N,
            ["changedMinutesAgo"] = t.ChangedMonthsAgo,
            ["changedSide"] = t.ChangedSide,
            ["mean"] = t.Mean,
            ["slope"] = t.Slope,
            ["slopeError"] = t.SlopeError,
            ["slopeCounts"] = t.SlopeCounts,
            ["rate"] = t.Rate,
            ["batches"] = t.Batches,
            ["loads"] = t.Loads,
            ["project"] = new JsonArray(t.Project(6).Select(v => (JsonNode)v).ToArray()),
            ["stockRate"] = t.StockRate,
            ["usesStock"] = t.UsesStock,
            ["recent"] = t.Recent,
            ["minutesToEmpty"] = t.MonthsToEmpty(storedNow),
            ["warning"] = t.Warning == null ? null : new JsonObject
            {
                ["minutes"] = t.Warning.Months,
                ["what"] = t.Warning.What,
                ["before"] = t.Warning.Before,
                ["after"] = t.Warning.After,
                ["rate"] = t.Warning.Rate,
            },
            ["warningMinutesToEmpty"] = t.WarningMonthsToEmpty(storedNow),
        };
    }

    private static Trend? Compute(JsonNode c)
    {
        double[]? stored = c["stored"] is JsonArray ? Series(c["stored"]) : null;
        return Trend.OfFlows(Series(c["made"]), Series(c["used"]), stored);
    }

    [Fact]
    public void MatchesSharedCases()
    {
        string path = CasesPath();
        var root = JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        var cases = root["cases"]!.AsArray();
        bool update = Environment.GetEnvironmentVariable("UPDATE_TREND_CASES") == "1";
        var failures = new List<string>();
        foreach (JsonNode? c in cases)
        {
            // Round trip, so numbers read back the same way as the expected ones from the file.
            JsonObject result = Result(Compute(c!), c!["storedNow"]!.GetValue<double>());
            // The chart forecast of one raw series (made), with its own fit and the single-load rule.
            result["forecastMade"] = new JsonArray(Forecast.Of(Series(c["made"]), 6).Select(v => (JsonNode)v).ToArray());
            var actual = JsonNode.Parse(result.ToJsonString())!.AsObject();
            if (update)
            {
                c["expected"] = actual;
                continue;
            }

            JsonNode? expected = c["expected"];
            Assert.True(expected != null, $"'{c["name"]}' has no expected values: run the tests once with UPDATE_TREND_CASES=1");
            Compare(c["name"]!.GetValue<string>(), expected, actual, failures);
        }

        if (update)
        {
            var options = new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
            File.WriteAllText(path, root.ToJsonString(options) + "\n");
            return;
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static void Compare(string where, JsonNode? expected, JsonNode? actual, List<string> failures)
    {
        switch (expected)
        {
            case JsonObject eo:
                var ao = actual as JsonObject;
                foreach (var (key, value) in eo)
                {
                    Compare($"{where}.{key}", value, ao?[key], failures);
                }

                break;
            case null:
                if (actual != null)
                {
                    failures.Add($"{where}: expected null, got {actual.ToJsonString()}");
                }

                break;
            case JsonValue ev when ev.TryGetValue(out double e):
                double? a = actual is JsonValue av && av.TryGetValue(out double x) ? x : null;
                if (a == null || Math.Abs(a.Value - e) > Tolerance * Math.Max(1, Math.Abs(e)))
                {
                    failures.Add($"{where}: expected {e}, got {actual?.ToJsonString() ?? "null"}");
                }

                break;
            default:
                if (expected.ToJsonString() != actual?.ToJsonString())
                {
                    failures.Add($"{where}: expected {expected.ToJsonString()}, got {actual?.ToJsonString() ?? "null"}");
                }

                break;
        }
    }
}
