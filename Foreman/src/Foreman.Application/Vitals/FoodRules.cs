using System;
using System.Collections.Generic;
using System.Linq;

namespace Foreman.Application.Vitals;

/// <summary>
/// Food in the game's own unit, months of food. A unit of one food does not feed as many people as a unit of another
/// (each food has its own people-days per unit), so foods only add up once each is turned into the months it feeds the
/// settlement: that is how the game counts its "months of food" too.
/// </summary>
public static class FoodRules
{
    /// <summary>
    /// The months of food one unit gives: its people-days (the game's <c>FoodProto.GetPopDaysFromQuantity</c>) over
    /// the people-days the settlement eats a month (people × the food need's consumption multiplier × 30 days).
    /// 0 when nobody eats.
    /// </summary>
    public static double MonthsPerUnit(double popDaysPerUnit, double popDaysEatenPerDay) =>
        popDaysEatenPerDay > 0 ? popDaysPerUnit / 30 / popDaysEatenPerDay : 0;

    /// <summary>
    /// Several foods' monthly series (oldest first) in months of food: each value times its food's months per unit,
    /// summed month by month. Series of different lengths line up at the newest month.
    /// </summary>
    public static List<double> SumInMonths(IEnumerable<(IReadOnlyList<double> Values, double MonthsPerUnit)> foods)
    {
        var list = foods.Where(food => food.Values.Count > 0).ToList();
        int length = list.Count == 0 ? 0 : list.Max(food => food.Values.Count);
        var sum = new double[length];
        foreach ((IReadOnlyList<double> values, double factor) in list)
        {
            int offset = length - values.Count;
            for (int i = 0; i < values.Count; i++)
            {
                sum[offset + i] += values[i] * factor;
            }
        }

        return sum.ToList();
    }

    /// <summary>
    /// What a food made a month on average over the months the game kept: harvests come in batches (38 Potato every 7
    /// months), so one month or the farms' expected yield says little. 0 when there is no history.
    /// </summary>
    public static double AverageMade(IReadOnlyList<double> madeMonths) => madeMonths.Count == 0 ? 0 : madeMonths.Average();

    /// <summary>
    /// What the farms growing it will add once all of them harvest, beyond what was made: a farm just planted. Null
    /// when they add nothing worth saying (under half a unit a month).
    /// </summary>
    public static double? NotHarvestedYet(double farmYieldPerMonth, double averageMade) =>
        farmYieldPerMonth - averageMade >= 0.5 ? Math.Round(farmYieldPerMonth - averageMade, 1) : null;
}
