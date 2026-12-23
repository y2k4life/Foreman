using Foreman.Application.Domain.Vitals;
using Foreman.Application.Vitals;

namespace Foreman.Application.Tests.Scorecard;

/// <summary>A way to judge a stock: from what can be seen at one reading, the level the row would show.</summary>
public interface IStockMethod
{
    string Name { get; }

    VitalsLevel Judge(StockView view, RunOutClock clock);

    /// <summary>Called before the first reading of a case, for a method that remembers earlier readings.</summary>
    void Start()
    {
    }
}
