using System.Text.Json;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// One save captured by <c>shared/vitals-cases/capture.mjs</c>: each food, fuel and maintenance stock with the game's
/// last 120 months and 120 days of made, used and stored (oldest first, ending with the last finished period).
/// </summary>
public sealed class SavedCapture
{
    /// <summary>The file name without <c>.json</c>.</summary>
    public string Name { get; set; } = "";

    public SavedDate Now { get; set; } = new SavedDate();

    public double Speed { get; set; }

    public List<SavedStock> Stocks { get; set; } = [];

    private static readonly JsonSerializerOptions s_options = new() { PropertyNameCaseInsensitive = true };

    public static SavedCapture Parse(string name, string json)
    {
        SavedCapture capture = JsonSerializer.Deserialize<SavedCapture>(json, s_options)
            ?? throw new InvalidDataException(name + ": empty capture");
        capture.Name = name;
        return capture;
    }

    /// <summary>Every capture in <c>shared/vitals-cases/</c>, by name.</summary>
    public static IReadOnlyList<SavedCapture> All()
    {
        string folder = Folder();
        return Directory.GetFiles(folder, "*.json")
            .OrderBy(path => path, StringComparer.Ordinal)
            .Select(path => Parse(Path.GetFileNameWithoutExtension(path), File.ReadAllText(path)))
            .ToList();
    }

    internal static string Folder()
    {
        for (DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            string path = Path.Combine(dir.FullName, "shared", "vitals-cases");
            if (Directory.Exists(path))
            {
                return path;
            }
        }

        throw new DirectoryNotFoundException("shared/vitals-cases not found above " + AppContext.BaseDirectory);
    }
}

/// <summary>The game date at capture: month 1–12, day 1–30.</summary>
public sealed class SavedDate
{
    public int Year { get; set; }

    public int Month { get; set; }

    public int Day { get; set; } = 1;
}

/// <summary>One stock of a capture.</summary>
public sealed class SavedStock
{
    public string Product { get; set; } = "";

    /// <summary>food, fuel or maintenance.</summary>
    public string Kind { get; set; } = "";

    /// <summary>Food only: people fed for a day by one unit.</summary>
    public double PeopleDaysPerUnit { get; set; }

    public double StoredNow { get; set; }

    /// <summary>Maintenance only: the pool's size.</summary>
    public double Capacity { get; set; }

    public SavedSeries Months { get; set; } = new SavedSeries();

    /// <summary>Empty for maintenance: the game keeps pools month by month only.</summary>
    public SavedSeries Days { get; set; } = new SavedSeries();
}

/// <summary>Made and used in each period, and the most stored in it; oldest first.</summary>
public sealed class SavedSeries
{
    public List<double> Made { get; set; } = [];

    public List<double> Used { get; set; } = [];

    public List<double> Stored { get; set; } = [];
}
