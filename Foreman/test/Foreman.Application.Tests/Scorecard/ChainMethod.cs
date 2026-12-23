using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// "Chain: can make now" (the private <c>vitals-design.md</c>, agreed 2026-12-22): the vitals' own
/// <see cref="ChainRules"/>, fed the simulated makers as they are on the day of the reading. Stocked but not reaching
/// the users is Critical now. Without a chain it falls back to today's method.
/// </summary>
public sealed class ChainMethod : IStockMethod
{
    private static readonly TodayMethod s_history = new();

    public string Name => "Chain (can make now)";

    public VitalsLevel Judge(StockView view, RunOutClock clock)
    {
        if (!view.Reaches || view.StoredNow <= 0)
        {
            return VitalsLevel.Critical;
        }

        if (view.Chain is null)
        {
            return s_history.Judge(view, clock);
        }

        IReadOnlyList<double> used = view.MonthUsed.Count > 0 ? view.MonthUsed : [view.DayUsed.TakeLast(StockRecords.DaysPerMonth).Sum()];
        return ChainRules.Stock("stock", "units", view.StoredNow, view.Capacity, used, view.Chain.Select(Maker).ToList(),
            view.LeadMonths, view.HarmAfterEmptyMonths, clock).Level;
    }

    private static ChainMaker Maker(MakerNow maker) => new(
        maker.Name,
        maker.State switch
        {
            MakerState.Stopped => ChainMakerState.Stopped,
            MakerState.Starved => ChainMakerState.Starved,
            _ => ChainMakerState.Making,
        },
        maker.Rate,
        maker.Uncertain,
        maker.Inputs.Select(input => new ChainUse(new ChainInput(input.Name, input.Stock, input.Rate), input.PerUnit)).ToList());
}
