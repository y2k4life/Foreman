using System.Globalization;
using System.Text;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>The scorecard as Markdown tables, written to <c>artifacts/scorecard.md</c> (git-ignored).</summary>
public static class ScorecardReport
{
    public static string ToMarkdown(IEnumerable<CaseScore> synthetic, IEnumerable<CaseScore> saves, IEnumerable<CaseScore>? recordings = null, IEnumerable<string>? flows = null)
    {
        var text = new StringBuilder();
        text.AppendLine("# Vitals scorecard");
        text.AppendLine();
        text.AppendLine("Targets: missed 0, false alarms under 10%, flicker under 2 an hour, steady warning at least the required minutes.");
        text.AppendLine("Real minutes at the speed shown. \"After cause\": from the stop or pause to the steady warning; "
            + "\"no time\": harm came sooner after the cause than the minutes required, so no method could warn in time.");
        text.AppendLine();
        text.AppendLine("## Synthetic cases");
        text.AppendLine();
        text.AppendLine("One reading per game day after 24 months of history.");
        text.AppendLine();
        Table(text, synthetic);
        text.AppendLine();
        text.AppendLine("## Saves");
        text.AppendLine();
        text.AppendLine("Captured with `shared/vitals-cases/capture.mjs`. \"months\": one reading per game month over the whole history; "
            + "\"days\": one reading per game day over the last 120 days the game kept. A player fixes things, so a warning that was "
            + "acted on counts as a false alarm here; misses and flicker are exact.");
        text.AppendLine();
        List<CaseScore> saved = saves.ToList();
        if (saved.Count == 0)
        {
            text.AppendLine("No captures yet.");
        }
        else
        {
            Table(text, saved);
        }

        text.AppendLine();
        text.AppendLine("## Recorded games");
        text.AppendLine();
        text.AppendLine("Recorded with `shared/vitals-cases/record.mjs`: what the chain run-out was given each game day, at the speed the "
            + "game mostly ran. \"Chain\" gives the rule the same again; \"Shown in game\" is what the game showed (after its hold). "
            + "A player fixes things, so a warning that was acted on counts as a false alarm here.");
        text.AppendLine();
        List<CaseScore> recorded = recordings?.ToList() ?? [];
        if (recorded.Count == 0)
        {
            text.AppendLine("No recordings yet.");
        }
        else
        {
            Table(text, recorded);
        }

        List<string> notStocks = flows?.ToList() ?? [];
        if (notStocks.Count > 0)
        {
            text.AppendLine();
            text.AppendLine("No longer judged as a stock (the game cannot store them: fed straight, judged by whether the makers keep up, "
                + "and at the turbines by the Power rule):");
            text.AppendLine();
            foreach (string flow in notStocks)
            {
                text.AppendLine($"- {flow}");
            }
        }

        return text.ToString();
    }

    private static void Table(StringBuilder text, IEnumerable<CaseScore> scores)
    {
        text.AppendLine("| Case | Speed | Method | Readings | Harm in (min) | Required (min) | Steady warning (min) | First warning (min) | Missed | After cause (min) | False alarms | Flicker / h | OK / Watch / Critical |");
        text.AppendLine("|---|---|---|---|---|---|---|---|---|---|---|---|---|");
        foreach (CaseScore score in scores)
        {
            text.AppendLine($"| {score.Case} | {Number(score.Speed)}x | {score.Method} | {score.Readings} | {Minutes(score.HarmMinutes)} | "
                + $"{Minutes(score.RequiredMinutes)} | {Minutes(score.SteadyWarningMinutes)} | {Minutes(score.FirstWarningMinutes)} | "
                + $"{Missed(score)} | {Minutes(score.WarnedAfterCauseMinutes)} | "
                + $"{Number(score.FalseAlarmShare * 100)}% ({score.FalseCriticalReadings} of {score.CriticalReadings}) | "
                + $"{Number(score.FlickerPerHour)} | {score.Levels} |");
        }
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

    /// <summary>"yes", or "yes (no time)" when harm came sooner after the cause than anyone could warn.</summary>
    private static string Missed(CaseScore score) =>
        score.RequiredMinutes is not double required ? "-"
        : !score.Missed ? "no"
        : score.CauseToHarmMinutes is double time && time < required ? "yes (no time)"
        : "**yes**";

    private static string Minutes(double? minutes) => minutes is double value ? Number(value) : "-";

    private static string Number(double value) => Math.Round(value, 1).ToString("0.#", CultureInfo.InvariantCulture);
}
