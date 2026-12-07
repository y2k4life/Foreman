namespace Foreman.Application.Domain.Power;

public sealed class TurbineRecent
{
    public int Seconds { get; set; }

    public double RunningPct { get; set; }

    public double AutoBalanceOffPct { get; set; }

    public int Starts { get; set; }

    public double PowerAvgKw { get; set; }

    public double? SpinUpAvgPct { get; set; }

    public double? ChargeMinPct { get; set; }

    public double? ChargeMaxPct { get; set; }
}
