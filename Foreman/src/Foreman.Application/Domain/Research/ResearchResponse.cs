using System.Collections.Generic;

namespace Foreman.Application.Domain.Research;

public sealed class ResearchResponse
{
    public bool Available { get; set; }

    public bool HasActiveLab { get; set; }

    public int ResearchedCount { get; set; }

    public int NodeCount { get; set; }

    public double StepsPerMonthAtFullSpeed { get; set; }

    /// <summary>What the labs made last month, paused time included (a lab paused half the month made half).</summary>
    public double StepsPerMonthLastMonth { get; set; }

    public ResearchNodeInfo? Current { get; set; }

    public List<ResearchNodeInfo> Queue { get; set; } = new List<ResearchNodeInfo>();

    public List<LabInfo> Labs { get; set; } = new List<LabInfo>();

    public List<ResearchNodeInfo>? Nodes { get; set; }
}
