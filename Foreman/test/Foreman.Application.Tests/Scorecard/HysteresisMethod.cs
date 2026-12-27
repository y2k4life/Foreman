using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// Any method with the vitals' hysteresis (<see cref="LevelMemory"/>): worse shows at once; better only after it held
/// for the lead time. Reads must come in day order; <see cref="Start"/> clears it between cases.
/// </summary>
public sealed class HysteresisMethod : IStockMethod
{
    private readonly IStockMethod _inner;

    private readonly LevelMemory _memory = new();

    public HysteresisMethod(IStockMethod inner)
    {
        _inner = inner;
    }

    public string Name => _inner.Name + " + hysteresis";

    public void Start()
    {
        _inner.Start();
        _memory.Clear();
    }

    public VitalsLevel Judge(StockView view, RunOutClock clock) =>
        _memory.Hold("stock", _inner.Judge(view, clock), view.Day, view.LeadMonths);
}
