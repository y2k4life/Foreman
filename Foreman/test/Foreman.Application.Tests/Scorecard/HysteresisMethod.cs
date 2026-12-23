using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// Any method with hysteresis: worse shows at once; better shows only after it held for the lead time (food 6 game
/// months, a crop's growth; fuel and maintenance 1), and then at the worst level seen while it held. A harvest landing
/// then no longer lifts Critical to Watch until the next harvest is due. Reads must come in day order;
/// <see cref="Start"/> clears it between cases.
/// </summary>
public sealed class HysteresisMethod : IStockMethod
{
    private readonly IStockMethod _inner;

    private VitalsLevel? _shown;

    private int? _betterSince;

    private VitalsLevel _worstSince;

    public HysteresisMethod(IStockMethod inner)
    {
        _inner = inner;
    }

    public string Name => _inner.Name + " + hysteresis";

    public void Start()
    {
        _inner.Start();
        _shown = null;
        _betterSince = null;
    }

    public VitalsLevel Judge(StockView view, RunOutClock clock)
    {
        VitalsLevel level = _inner.Judge(view, clock);
        if (_shown is not VitalsLevel shown || level >= shown)
        {
            _shown = level;
            _betterSince = null;
            return level;
        }

        if (_betterSince is null)
        {
            _betterSince = view.Day;
            _worstSince = level;
        }
        else if (level > _worstSince)
        {
            _worstSince = level;
        }

        int hold = (int)Math.Round(Math.Max(1, view.LeadMonths) * StockRecords.DaysPerMonth);
        if (view.Day - _betterSince.Value >= hold)
        {
            _shown = _worstSince;
            _betterSince = null;
        }

        return _shown.Value;
    }
}
