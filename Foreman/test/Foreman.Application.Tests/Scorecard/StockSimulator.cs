namespace Foreman.Application.Tests.Scorecard;

/// <summary>Runs a <see cref="StockCase"/> day by day and records it the way the game does.</summary>
public static class StockSimulator
{
    private const double Empty = 1e-9;

    public static StockRecords Run(StockCase stockCase)
    {
        int days = stockCase.Months * StockRecords.DaysPerMonth;
        var dayMade = new double[days];
        var dayUsed = new double[days];
        var dayStock = new double[days];
        var dayReaches = new bool[days];
        IReadOnlyList<MakerNow>[]? dayChain = stockCase.Makers is null ? null : new IReadOnlyList<MakerNow>[days];
        double[][] inputs = (stockCase.Makers ?? []).Select(maker => maker.Inputs.Select(input => input.Start).ToArray()).ToArray();
        double stock = stockCase.Start;
        int? emptyDay = null;
        for (int day = 0; day < days; day++)
        {
            double room = Math.Max(0, stockCase.Capacity - stock);
            double made;
            if (stockCase.Makers is null)
            {
                made = stockCase.Made(day);
                if (made > room)
                {
                    made = stockCase.WaitsForRoom ? 0 : room;
                }
            }
            else
            {
                (made, dayChain![day]) = Make(stockCase, day, room, inputs);
            }

            bool reaches = stockCase.Reaches(day);
            double wanted = stockCase.Used(day);
            double used = reaches ? Math.Min(wanted, stock + made) : 0;
            stock = Math.Min(stockCase.Capacity, stock + made - used);
            if (emptyDay is null && wanted - used > Empty)
            {
                emptyDay = day;
            }

            dayMade[day] = made;
            dayUsed[day] = used;
            dayStock[day] = stock;
            dayReaches[day] = reaches;
        }

        int months = stockCase.Months;
        int? harmDay = emptyDay is int empty ? empty + (int)Math.Round(stockCase.HarmAfterEmptyMonths * StockRecords.DaysPerMonth) : null;
        return new StockRecords
        {
            Case = stockCase,
            DayMade = dayMade,
            DayUsed = dayUsed,
            DayStock = dayStock,
            MonthMade = Enumerable.Range(0, months).Select(m => Month(dayMade, m).Sum()).ToArray(),
            MonthUsed = Enumerable.Range(0, months).Select(m => Month(dayUsed, m).Sum()).ToArray(),
            MonthStored = Enumerable.Range(0, months).Select(m => Month(dayStock, m).Max()).ToArray(),
            EmptyDay = emptyDay,
            HarmDay = harmDay is int harm && harm < days ? harm : null,
            DayChain = dayChain,
            DayReaches = dayReaches,
            SureHarmDay = SureHarm(stockCase, dayStock),
        };
    }

    /// <summary>
    /// For each day: the stock run on with only the makers that are not uncertain, from that day's stock, until it is
    /// empty (plus the harm delay). Inputs and room are left out: the steady makers make what they made that day.
    /// </summary>
    private static int?[]? SureHarm(StockCase stockCase, double[] dayStock)
    {
        if (stockCase.Makers is not { } makers || !makers.Any(maker => maker.Uncertain))
        {
            return null;
        }

        // Run on past the end of the case (the makers and the use are functions of the day), so a reading near the end
        // is judged by when the harm would come, not by the case being over.
        int days = dayStock.Length;
        int until = days + 240 * StockRecords.DaysPerMonth;
        var steady = makers.Where(maker => !maker.Uncertain).ToList();
        var net = Enumerable.Range(0, until)
            .Select(day => steady.Where(m => m.State(day) != MakerState.Stopped).Sum(m => m.Made(day)) - (stockCase.Reaches(day) ? stockCase.Used(day) : 0))
            .ToArray();
        int harmAfter = (int)Math.Round(stockCase.HarmAfterEmptyMonths * StockRecords.DaysPerMonth);
        var harm = new int?[days];
        for (int from = 0; from < days; from++)
        {
            double stock = dayStock[from];
            for (int day = from + 1; day < until; day++)
            {
                stock = Math.Min(stockCase.Capacity, stock + net[day]);
                if (stock < -Empty)
                {
                    harm[from] = day + harmAfter;
                    break;
                }
            }
        }

        return harm;
    }

    /// <summary>
    /// One day of the chain: the inputs' makers add to their stocks, then each maker makes what its inputs and the room
    /// allow, and takes its inputs for it. Returns what was made and the makers as they ended the day.
    /// </summary>
    private static (double Made, IReadOnlyList<MakerNow> Chain) Make(StockCase stockCase, int day, double room, double[][] inputs)
    {
        double made = 0;
        var chain = new List<MakerNow>();
        for (int m = 0; m < stockCase.Makers!.Count; m++)
        {
            MakerCase maker = stockCase.Makers[m];
            double[] stocks = inputs[m];
            for (int i = 0; i < maker.Inputs.Count; i++)
            {
                InputCase input = maker.Inputs[i];
                stocks[i] += input.Working(day) ? input.Rate(day) / StockRecords.DaysPerMonth : 0;
            }

            MakerState state = maker.State(day);
            if (state != MakerState.Stopped)
            {
                double want = maker.Made(day);
                double need = want > 0 ? want : maker.Rate / StockRecords.DaysPerMonth;
                bool starved = maker.Inputs
                    .Select((input, i) => !input.Reachable(day) || stocks[i] < input.PerUnit * need - Empty)
                    .Any(missing => missing);
                double can = want;
                for (int i = 0; i < maker.Inputs.Count; i++)
                {
                    InputCase input = maker.Inputs[i];
                    can = Math.Min(can, input.Reachable(day) ? stocks[i] / input.PerUnit : 0);
                }

                if (can > room)
                {
                    state = MakerState.WaitingForRoom;
                    can = stockCase.WaitsForRoom ? 0 : room;
                }
                else
                {
                    state = starved ? MakerState.Starved : MakerState.Working;
                }

                for (int i = 0; i < maker.Inputs.Count; i++)
                {
                    stocks[i] -= can * maker.Inputs[i].PerUnit;
                }

                made += can;
                room -= can;
            }

            chain.Add(new MakerNow
            {
                Name = maker.Name,
                State = state,
                Rate = maker.Rate,
                Uncertain = maker.Uncertain,
                Inputs = maker.Inputs.Select((input, i) => new InputNow
                {
                    Name = input.Name,
                    PerUnit = input.PerUnit,
                    Stock = stocks[i],
                    Rate = input.Working(day) ? input.Rate(day) : 0,
                }).ToList(),
            });
        }

        return (made, chain);
    }

    private static IEnumerable<double> Month(double[] values, int month) =>
        values.Skip(month * StockRecords.DaysPerMonth).Take(StockRecords.DaysPerMonth);
}
