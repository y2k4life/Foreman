using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>
/// What the vitals' chain run-out was given on one read (<c>/api/v1/mod/foreman/vitals/inputs</c>): each stock it judged
/// from its makers now, with the makers and their inputs, and the level it gave. The recorder saves one a game day,
/// so the scorecard can run the rule again on a real game.
/// </summary>
public sealed class VitalsInputsResponse
{
    public string Note { get; set; } = "";

    public int Year { get; set; }

    public int Month { get; set; }

    public int Day { get; set; }

    /// <summary>Days since the game started (30 a month): the day the levels are kept by.</summary>
    public int GameDay { get; set; }

    /// <summary>The speed the real minutes were counted at.</summary>
    public double Speed { get; set; }

    public bool Paused { get; set; }

    public double YellowMinutes { get; set; }

    public double RedMinutes { get; set; }

    public List<VitalsStockInputs> Stocks { get; set; } = new List<VitalsStockInputs>();
}
