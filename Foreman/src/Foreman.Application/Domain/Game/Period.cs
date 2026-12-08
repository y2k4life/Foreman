namespace Foreman.Application.Domain.Game;

/// <summary>The periods of a flow in <c>/api/v1/products/stats</c>, in the order the game writes them.</summary>
public enum Period
{
    ThisMonth,
    LastMonth,
    ThisYear,
    LastYear,
    Lifetime,
}
