using System.IO.Compression;
using System.Text.Json;
using System.Text.Json.Serialization;
using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// A game recorded by <c>shared/vitals-cases/record.mjs</c>: what the chain run-out was given each game day
/// (<see cref="VitalsInputsResponse"/>), so the scorecard can give the rule the same again and score it against what
/// the stock really did. Unlike a capture it holds the makers' states, so the shipping rule can be scored on it.
/// </summary>
public sealed class SavedRecording
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public string Name { get; set; } = "";

    public List<VitalsInputsResponse> Days { get; set; } = [];

    /// <summary>Reads a recording (gzip JSON), carrying each stock's months forward to the days that left them out.</summary>
    public static SavedRecording Parse(string name, Stream gzip)
    {
        using var unzip = new GZipStream(gzip, CompressionMode.Decompress);
        SavedRecording recording = JsonSerializer.Deserialize<SavedRecording>(unzip, s_options)
            ?? throw new InvalidDataException(name + ": empty recording");
        recording.Name = name;
        var months = new Dictionary<string, VitalsStockInputs>();
        foreach (VitalsStockInputs stock in recording.Days.SelectMany(day => day.Stocks))
        {
            if (stock.UsedMonths.Count == 0 && months.TryGetValue(stock.Key, out VitalsStockInputs? last))
            {
                stock.UsedMonths = last.UsedMonths;
                stock.StoredMonths = last.StoredMonths;
            }

            months[stock.Key] = stock;
        }

        return recording;
    }

    /// <summary>Every recording in <c>shared/vitals-cases/</c> (<c>*.recording.json.gz</c>), by name.</summary>
    public static IReadOnlyList<SavedRecording> All()
    {
        string folder = SavedCapture.Folder();
        return Directory.GetFiles(folder, "*.recording.json.gz")
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path =>
            {
                using FileStream file = File.OpenRead(path);
                return Parse(Path.GetFileName(path).Replace(".recording.json.gz", "", StringComparison.Ordinal), file);
            })
            .ToList();
    }

    /// <summary>
    /// Products the game cannot store, which recordings made before FlowRules (2026-12-27) judged as a stock: they are
    /// fed straight, so the mod no longer gives them a run-out, and the scorecard does not score them.
    /// </summary>
    public static readonly IReadOnlyList<string> NotStocks = ["Product_SteamHi", "Product_SteamLP", "Product_SteamSp", "Product_SteamDepleted"];

    /// <summary>The recorded keys of <see cref="NotStocks"/>, with the days the game showed each Critical.</summary>
    public IReadOnlyList<(string Key, int CriticalDays)> Flows() => Days
        .SelectMany(day => day.Stocks)
        .Where(IsFlow)
        .GroupBy(stock => stock.Key)
        .OrderBy(group => group.Key, StringComparer.Ordinal)
        .Select(group => (group.Key, group.Count(stock => stock.Shown == VitalsLevel.Critical)))
        .ToList();

    private static bool IsFlow(VitalsStockInputs stock) =>
        NotStocks.Any(product => stock.Key.Contains("." + product + ".", StringComparison.Ordinal) || stock.Key.EndsWith("." + product, StringComparison.Ordinal));

    /// <summary>The speed the game mostly ran at (the median of the days').</summary>
    public double Speed => Days.Count == 0 ? 1 : Days.Select(day => day.Speed).OrderBy(speed => speed).ElementAt(Days.Count / 2);

    /// <summary>
    /// Each stock as records the scorer reads, a recorded day a day: the stock each day, and harm on the first day it
    /// sat empty (for maintenance also under 1% of the pool) plus its harm delay.
    /// </summary>
    public IReadOnlyList<RecordedStock> Stocks()
    {
        var result = new List<RecordedStock>();
        foreach (string key in Days.SelectMany(day => day.Stocks).Where(stock => !IsFlow(stock)).Select(stock => stock.Key).Distinct().OrderBy(key => key, StringComparer.Ordinal))
        {
            VitalsStockInputs?[] inputs = Days.Select(day => day.Stocks.FirstOrDefault(stock => stock.Key == key)).ToArray();
            VitalsStockInputs first = inputs.First(stock => stock is not null)!;
            double[] stored = new double[inputs.Length];
            double last = first.Stored;
            for (int day = 0; day < inputs.Length; day++)
            {
                last = inputs[day]?.Stored ?? last;
                stored[day] = last;
            }

            double empty = Math.Max(0.5 * (first.Unit == "months of food" ? 0.01 : 1), (first.Capacity ?? 0) * 0.01);
            int emptyDay = Array.FindIndex(stored, value => value <= empty);
            // A day with no record after the stock was seen near empty: the game judged it empty now (Critical),
            // with no run-out to record.
            bool[] emptyNow = inputs.Select((input, day) => input is null && day > 0 && stored[day] <= empty).ToArray();
            // The cause: the first day fewer makers were making than the day before (a pause, a cut input), or the
            // stock fell by more than a month of use in a day (deleted, lost).
            int causeDay = Enumerable.Range(1, Math.Max(0, inputs.Length - 1))
                .FirstOrDefault(day => inputs[day] is VitalsStockInputs now && inputs[day - 1] is VitalsStockInputs before
                    && (Making(now) < Making(before) || before.Stored - now.Stored > MonthOfUse(now)), -1);
            int? harm = emptyDay >= 0 ? emptyDay + (int)Math.Round(first.HarmAfterMonths * StockRecords.DaysPerMonth) : null;
            // All food feeds everyone: a finished month with nothing eaten while food was in storage is harm too
            // (markets paused, food that does not reach them), from the start of that month (as SavedCases).
            if (key == "food" && UnfedDay(inputs, empty) is int unfed && (harm is null || unfed < harm))
            {
                harm = unfed;
            }
            var stockCase = new StockCase
            {
                Name = $"{Name}: {key}",
                Kind = key.StartsWith("maintenance", StringComparison.Ordinal) ? "Maintenance" : key == "food" ? "Food" : "Supply",
                Months = (inputs.Length + StockRecords.DaysPerMonth - 1) / StockRecords.DaysPerMonth,
                WarmUpMonths = 0,
                Start = stored.FirstOrDefault(),
                Capacity = first.Capacity ?? double.MaxValue,
                Used = _ => 0,
                HarmAfterEmptyMonths = first.HarmAfterMonths,
                LeadMonths = first.LeadMonths,
                CauseDay = causeDay > 0 ? causeDay : null,
            };
            double[] zeros = new double[inputs.Length];
            // The recorded methods read the months from the record of the day; the scorer only slices these.
            double[] months = new double[stockCase.Months + 1];
            result.Add(new RecordedStock(new StockRecords
            {
                Case = stockCase,
                DayMade = zeros,
                DayUsed = zeros,
                DayStock = stored,
                MonthMade = months,
                MonthUsed = months,
                MonthStored = months,
                EmptyDay = emptyDay >= 0 ? emptyDay : null,
                HarmDay = harm < inputs.Length ? harm : null,
            }, inputs, emptyNow, Days.Select(day => day.Speed > 0 ? day.Speed : 1).ToArray()));
        }

        return result;
    }

    /// <summary>
    /// The first day of the first recorded month with nothing eaten while the stock was above empty: the day the
    /// month shows up, less a month; null when none.
    /// </summary>
    private static int? UnfedDay(VitalsStockInputs?[] inputs, double empty)
    {
        for (int day = 1; day < inputs.Length; day++)
        {
            if (inputs[day] is VitalsStockInputs now && inputs[day - 1] is VitalsStockInputs before
                && now.UsedMonths.Count > 0 && now.UsedMonths[^1] <= 0 && !ReferenceEquals(now.UsedMonths, before.UsedMonths)
                && !now.UsedMonths.SequenceEqual(before.UsedMonths) && before.Stored > empty)
            {
                return Math.Max(0, day - StockRecords.DaysPerMonth);
            }
        }

        return null;
    }

    /// <summary>The average use a game month over the recorded months; infinite when nothing is used.</summary>
    private static double MonthOfUse(VitalsStockInputs stock) =>
        stock.UsedMonths.Count > 0 && stock.UsedMonths.Average() > 0 ? stock.UsedMonths.Average() : double.PositiveInfinity;

    private static int Making(VitalsStockInputs stock) => stock.Makers.Count(maker => maker.State == "making");
}

/// <summary>One stock of a recording: the records the scorer reads, what the rule was given each day, and the days it was empty now.</summary>
public sealed record RecordedStock(StockRecords Records, IReadOnlyList<VitalsStockInputs?> Inputs, IReadOnlyList<bool> EmptyNow, IReadOnlyList<double> Speeds);

/// <summary>
/// The shipping chain rule on a recording: each day, the rule given what it was given that day in game
/// (<see cref="ChainRecord.Judge"/>), at that day's speed; Critical on a day it was empty now, OK on another day it was
/// not judged.
/// </summary>
public sealed class RecordedChainMethod : IStockMethod
{
    private readonly RecordedStock _stock;

    public RecordedChainMethod(RecordedStock stock)
    {
        _stock = stock;
    }

    public string Name => "Chain (can make now)";

    /// <summary>
    /// For maintenance, recorded before the mod gave the rule its stock by month: the stock at the end of each game
    /// month recorded before this day (the last 24), as the game's month series would give it.
    /// </summary>
    private IReadOnlyList<double>? RecordedMonths(VitalsStockInputs record, int day)
    {
        if (record.StoredMonths is not null || !record.Key.StartsWith("maintenance", StringComparison.Ordinal))
        {
            return null;
        }

        int months = day / StockRecords.DaysPerMonth;
        return Enumerable.Range(Math.Max(0, months - StockView.MonthsRead), Math.Min(months, StockView.MonthsRead))
            .Select(month => _stock.Records.DayStock[(month + 1) * StockRecords.DaysPerMonth - 1])
            .ToList();
    }

    public VitalsLevel Judge(StockView view, RunOutClock clock) =>
        _stock.Inputs[view.Day] is VitalsStockInputs record
            ? ChainRecord.Judge(record, new RunOutClock(_stock.Speeds[view.Day], clock.Settings), RecordedMonths(record, view.Day)).Level
        : _stock.EmptyNow[view.Day] ? VitalsLevel.Critical
        : VitalsLevel.Ok;
}

/// <summary>What the game showed each recorded day (after its hold): the scorecard of the real game, not a replay.</summary>
public sealed class ShownInGameMethod : IStockMethod
{
    private readonly RecordedStock _stock;

    public ShownInGameMethod(RecordedStock stock)
    {
        _stock = stock;
    }

    public string Name => "Shown in game";

    public VitalsLevel Judge(StockView view, RunOutClock clock) =>
        _stock.Inputs[view.Day]?.Shown ?? (_stock.EmptyNow[view.Day] ? VitalsLevel.Critical : VitalsLevel.Ok);
}
