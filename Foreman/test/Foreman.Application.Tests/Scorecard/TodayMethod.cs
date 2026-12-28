using Foreman.Application.Domain.Vitals;
using Foreman.Application.Trends;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// The method the vitals use today, unchanged: the trend of monthly made − used (<see cref="Trend.OfFlows"/>) and the
/// stock run-out (<see cref="RunOutRules.Stock"/>), as <c>VitalsReport.StockRunOut</c> calls them; critical when the
/// stock is empty now. The baseline every other method has to beat.
/// </summary>
public sealed class TodayMethod : IStockMethod
{
    public string Name => "Today (trend of made − used)";

    public VitalsLevel Judge(StockView view, RunOutClock clock)
    {
        if (view.StoredNow <= 0)
        {
            return VitalsLevel.Critical;
        }

        Trend? trend = Trend.OfFlows(view.MonthMade, view.MonthUsed, null);
        return RunOutRules.Stock("stock", "units", view.StoredNow, trend, clock, VitalsLevel.Critical, view.MonthStored).Level;
    }
}
