namespace Foreman.Application.Vitals;

/// <summary>
/// A supply with no stock to judge: none stored, or one the game cannot store (steam: what sits in the pipes is not a
/// stock). It is fed straight from its makers, so it is judged by whether they keep up, not by a run-out. Seen
/// 2026-12-27, normal-play: Steam (high) at 12 to 33 in the pipes read "empty in ~8 min" on 174 days while the power
/// was met; when steam really runs short the turbines show it, and the Power rule judges whether they are needed.
/// </summary>
public static class FlowRules
{
    /// <summary>Made under this share of used is not keeping up (pipes and buffers even out the rest).</summary>
    public const double KeepsUpShare = 0.95;

    /// <summary>Judged as a flow, not a stock: the game cannot store it, or none is stored.</summary>
    public static bool IsFlow(bool storable, double stored) => !storable || stored <= 0;

    /// <summary>
    /// Its makers keep up: the game cannot store it, nothing uses it, or what they made covers what was used last month
    /// and over the year. What the game cannot store is never short here: used over made is what sat in the pipes from
    /// the month before (seen 2026-12-27: steam made 48, used 53, Power read Critical while it was met); steam really
    /// short shows at the turbines, which the Power rule judges.
    /// </summary>
    public static bool KeepsUp(bool storable, bool used, double lastMonthMade, double lastMonthUsed, double yearMade, double yearUsed) =>
        !storable || !used || (lastMonthMade >= lastMonthUsed * KeepsUpShare && yearMade >= yearUsed * KeepsUpShare);
}
