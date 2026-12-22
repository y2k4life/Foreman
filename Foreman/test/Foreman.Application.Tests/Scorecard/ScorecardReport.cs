using System.Globalization;
using System.Text;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>The scorecard as a Markdown table, written to <c>artifacts/scorecard.md</c> (git-ignored).</summary>
public static class ScorecardReport
{
    public static string ToMarkdown(IEnumerable<CaseScore> scores)
    {
        var text = new StringBuilder();
        text.AppendLine("# Vitals scorecard");
        text.AppendLine();
        text.AppendLine("Synthetic cases, one reading per game day after 24 months of history. Real minutes at the speed shown.");
        text.AppendLine("Targets: missed 0, false alarms under 10%, flicker under 2 an hour, steady warning at least the required minutes.");
        text.AppendLine();
        text.AppendLine("| Case | Speed | Method | Harm in (min) | Required (min) | Steady warning (min) | First warning (min) | Missed | False alarms | Flicker / h | OK / Watch / Critical |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (CaseScore score in scores)
        {
            text.AppendLine($"| {score.Case} | {Number(score.Speed)}x | {score.Method} | {Minutes(score.HarmMinutes)} | "
                + $"{Minutes(score.RequiredMinutes)} | {Minutes(score.SteadyWarningMinutes)} | {Minutes(score.FirstWarningMinutes)} | "
                + $"{(score.HarmMinutes is null ? "-" : score.Missed ? "**yes**" : "no")} | "
                + $"{Number(score.FalseAlarmShare * 100)}% ({score.FalseCriticalReadings} of {score.CriticalReadings}) | "
                + $"{Number(score.FlickerPerHour)} | {score.Levels} |");
        }

        return text.ToString();
    }

    /// <summary>Writes the report under <c>artifacts/</c> at the repository root; returns the path.</summary>
    public static string Write(string markdown)
    {
        for (DirectoryInfo? dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "shared")))
            {
                string folder = Path.Combine(dir.FullName, "artifacts");
                Directory.CreateDirectory(folder);
                string path = Path.Combine(folder, "scorecard.md");
                File.WriteAllText(path, markdown);
                return path;
            }
        }

        throw new DirectoryNotFoundException("repository root (with shared/) not found above " + AppContext.BaseDirectory);
    }

    private static string Minutes(double? minutes) => minutes is double value ? Number(value) : "-";

    private static string Number(double value) => Math.Round(value, 1).ToString("0.#", CultureInfo.InvariantCulture);
}
