namespace Foreman.Application.Domain.Power;

public sealed class TurbineInfo : SimpleInfo
{
    public bool Paused { get; set; }

    public string State { get; set; } = "";

    public bool AutoBalance { get; set; }

    public bool OffByAutoBalance { get; set; }

    public double? SpinUpPct { get; set; }

    public int PowerKw { get; set; }

    public int MaxPowerKw { get; set; }

    public double EfficiencyPct { get; set; }

    public string Input { get; set; } = "";

    public Productivity? LastMonth { get; set; }

    public TurbineRecent? Recent { get; set; }
}
