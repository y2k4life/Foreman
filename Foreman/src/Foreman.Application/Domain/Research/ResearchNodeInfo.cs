using System.Collections.Generic;

namespace Foreman.Application.Domain.Research;

public sealed class ResearchNodeInfo
{
    public string Id { get; set; } = "";

    public string Name { get; set; } = "";

    public string State { get; set; } = "";

    public long StepsDone { get; set; }

    public long Cost { get; set; }

    public double ProgressPct { get; set; }

    public int TimesResearched { get; set; }

    public int MaxResearchCount { get; set; }

    public List<string> Parents { get; set; } = new List<string>();

    public string? Lab { get; set; }

    public int? LabTier { get; set; }

    public bool CanBeEnqueued { get; set; }

    public int? InQueue { get; set; }

    public bool LockedByCondition { get; set; }
}
