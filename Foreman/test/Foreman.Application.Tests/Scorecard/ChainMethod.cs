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

        IReadOnlyList<double> used = view.MonthUsed.Count > 0 ? view.MonthUsed : [view.DayUsed.TakeLast(StockRecords.DaysPerMonth).Sum()];
        // As the mod's SupplyRunOut: without a chain, today's method, unless nothing uses it now.
        if (view.Chain is null && !ChainRules.NotUsedNow(view.MonthUsed))
        {
            return s_history.Judge(view, clock);
        }

        return ChainRules.Stock("stock", "units", view.StoredNow, view.Capacity, used, (view.Chain ?? []).Select(Maker).ToList(),
            view.LeadMonths, view.HarmAfterEmptyMonths, clock,
            // As the mod: maintenance and supplies give the rule their stock by month; food does not.
            storedMonths: view.Kind == "Food" ? null : view.MonthStored).Level;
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
        maker.Inputs.Select(Use).ToList());

    /// <summary>
    /// An input with its own inputs, as far as the case goes (one judgment per chain): its makers at full rate unless
    /// stopped, limited by what they run on; without inputs of its own, what they make now.
    /// </summary>
    private static ChainUse Use(InputNow input) => new(
        input.Inputs.Count > 0
            ? new ChainInput(input.Name, input.Stock, input.FullRate, input.OtherUse, input.Inputs.Select(Use).ToList())
            : new ChainInput(input.Name, input.Stock, input.Rate, input.OtherUse),
        input.PerUnit);
}
