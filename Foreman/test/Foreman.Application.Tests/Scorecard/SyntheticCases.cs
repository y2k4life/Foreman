namespace Foreman.Application.Tests.Scorecard;

/// <summary>
/// The synthetic cases of the design: each has a known answer. Days count from 0, 30 a game month. Lead times and
/// harm points follow the design table: food 6 months of lead (the game's red line, about a crop's growth), fuel and
/// maintenance 1; maintenance harm 6 months after the pool is empty (buildings hold up to 24 months of points and
/// break down below 75%).
/// </summary>
public static class SyntheticCases
{
    private const int Days = StockRecords.DaysPerMonth;

    internal const double FoodLead = 6;

    internal const double ShortLead = 1;

    internal const double MaintenanceCushion = 6;

    public static IReadOnlyList<StockCase> All { get; } =
    [
        new StockCase
        {
            Name = "Food: harvests keep up",
            Kind = "Food",
            Start = 120,
            Used = _ => 10.0 / Days,
            Makers = [Maker("Farms", day => day % (6 * Days) == 6 * Days - 1 ? 66 : 0, 11)],
            LeadMonths = FoodLead,
        },
        new StockCase
        {
            // Like the save that flickered: two farms out of step, made about 2% over eaten.
            Name = "Food: two farms, near balance",
            Kind = "Food",
            Start = 160,
            Used = _ => 10.8 / Days,
            Makers =
            [
                Maker("Farm A", day => day % (7 * Days) == 7 * Days - 1 ? 38 : 0, 38.0 / 7),
                Maker("Farm B", day => day % (5 * Days) == 3 * Days - 1 ? 28 : 0, 28.0 / 5),
            ],
            LeadMonths = FoodLead,
        },
        new StockCase
        {
            Name = "Food: harvests slowly losing",
            Kind = "Food",
            Start = 170,
            Used = _ => 10.0 / Days,
            Makers = [Maker("Farms", day => day % (6 * Days) == 6 * Days - 1 ? 48 : 0, 8)],
            LeadMonths = FoodLead,
        },
        new StockCase
        {
            Name = "Fuel: steady decline",
            Kind = "Fuel",
            Start = 420,
            Capacity = 1000,
            WaitsForRoom = true,
            Used = _ => 25.0 / Days,
            Makers = [Maker("Distiller", _ => 20.0 / Days, 20)],
            LeadMonths = ShortLead,
        },
        new StockCase
        {
            Name = "Fuel: refuel steps, keeps up",
            Kind = "Fuel",
            Start = 500,
            Capacity = 1000,
            WaitsForRoom = true,
            Used = day => day % 68 == 67 ? 45 : 0,
            Makers = [Maker("Distiller", _ => 22.0 / Days, 22)],
            LeadMonths = ShortLead,
        },
        new StockCase
        {
            Name = "Fuel: distiller stops at month 40",
            Kind = "Fuel",
            Start = 600,
            Capacity = 1000,
            WaitsForRoom = true,
            Used = _ => 20.0 / Days,
            Makers =
            [
                new MakerCase
                {
                    Name = "Distiller",
                    Made = _ => 25.0 / Days,
                    Rate = 25,
                    State = day => day < 40 * Days ? MakerState.Working : MakerState.Stopped,
                },
            ],
            CauseDay = 40 * Days,
            LeadMonths = ShortLead,
        },
        new StockCase
        {
            Name = "Maintenance: use growing",
            Kind = "Maintenance",
            Start = 1200,
            Capacity = 1320,
            WaitsForRoom = true,
            Used = day => (80 + 1.0 * day / Days) / Days,
            Makers = [Maker("Depots", day => day % 6 == 5 ? 20 : 0, 100)],
            HarmAfterEmptyMonths = MaintenanceCushion,
            LeadMonths = ShortLead,
        },
        new StockCase
        {
            Name = "Maintenance: depots wait on a full pool",
            Kind = "Maintenance",
            Start = 1300,
            Capacity = 1320,
            WaitsForRoom = true,
            Used = _ => 80.0 / Days,
            Makers = [Maker("Depots", day => day % 6 == 5 ? 20 : 0, 100)],
            HarmAfterEmptyMonths = MaintenanceCushion,
            LeadMonths = ShortLead,
        },

        // The chain cases (agreed 2026-12-22): makers with a state and inputs. Mechanical Parts: 600 held, 60 a month
        // used, the assemblies make 30 every 10 days (90 a month) and wait for room.
        Parts("Parts: backlog, Iron in stock", Iron(start: 2000, rate: 150)),
        Parts("Parts: backlog, Iron runs out", Iron(start: 300, rate: 70, working: day => day < 60 * Days), cause: 60 * Days),
        Parts("Parts: starved, Iron in stock", Iron(start: 2000, rate: 150, reachable: day => day < 60 * Days), cause: 60 * Days),
        Parts("Parts: starved, Iron gone", Iron(start: 50, rate: 60, working: day => day < 60 * Days), cause: 60 * Days),
        // One judgment per chain (planned 2026-12-26): three links, the pool ← depots ← Mechanical Parts ← Iron, with
        // the save's numbers: pool 2514 of 2640, used 263 a month, depots make 440; Parts 36 a month, 15 of them per
        // 263 points, 5.7 a month to other users; Iron made 40.7, 31.8 a month to other users (1 Iron a part assumed).
        new StockCase
        {
            // Seen 2026-12-27: Mechanical Parts nobody makes, used 12 a month by a depot until its input was turned
            // off; what is left is used by nothing since. It never runs out.
            Name = "Parts: nothing makes them, the only user stops",
            Kind = "Parts",
            Start = 80,
            Used = day => day < 4 * Days ? 12.0 / Days : 0,
            LeadMonths = ShortLead,
        },
        Maintenance("Maintenance: Iron short upstream", parts: 419, iron: 503),
        Maintenance("Maintenance: Iron short, large Parts stock", parts: 3000, iron: 503),
        Maintenance("Maintenance: the Parts makers stop, Iron plenty", parts: 419, iron: 2000, partsStop: 40 * Days),
        new StockCase
        {
            // Electronics from Rubber 2 + Copper 12 → 12. Rubber's makers fall from 7 to 2 a month at month 40: the
            // 6.7 Rubber a month the use needs runs out first; Copper never does.
            Name = "Electronics: two inputs, Rubber runs out",
            Kind = "Parts",
            Start = 800,
            Capacity = 800,
            WaitsForRoom = true,
            Used = _ => 40.0 / Days,
            Makers =
            [
                new MakerCase
                {
                    Name = "Assemblies",
                    Made = day => day % 15 == 14 ? 30 : 0,
                    Rate = 60,
                    Inputs =
                    [
                        new InputCase { Name = "Rubber", PerUnit = 2.0 / 12, Start = 30, Rate = day => day < 40 * Days ? 7 : 2 },
                        new InputCase { Name = "Copper", PerUnit = 1, Start = 500, Rate = _ => 100 },
                    ],
                },
            ],
            CauseDay = 40 * Days,
            LeadMonths = ShortLead,
        },
        new StockCase
        {
            // Seen in game 2026-12-25 at 3x: Electronics 413 held, the assembly full of it (a backlog), can make 12 a
            // month; use grew 0.2 a month to about 6. Here use grows from 4 to 10 over 30 months, then stays: the
            // makers stay ahead, so it never runs out.
            Name = "Electronics: use grows slowly, makers ahead",
            Kind = "Parts",
            Start = 413,
            Capacity = 450,
            WaitsForRoom = true,
            Used = day => Math.Min(10, 4 + 0.2 * day / Days) / Days,
            Makers = [Maker("Assembly", day => day % 15 == 14 ? 6 : 0, 12)],
            LeadMonths = ShortLead,
        },
        new StockCase
        {
            // Like the two-farms save: an irrigated farm harvests 28 every 3 months; the rain-fed one beside it waits on
            // rain, 13 to 32 when it comes, and loses a crop now and then. Both show a yield of 110 a year. Eaten 12.4
            // a month: the stock rises.
            Name = "Food: rain-fed farm beside an irrigated one",
            Kind = "Food",
            Start = 300,
            Used = _ => 12.4 / Days,
            Makers =
            [
                Maker("Irrigated farm", day => day % (3 * Days) == 3 * Days - 1 ? 28 : 0, 28.0 / 3),
                new MakerCase { Name = "Rain-fed farm", Made = RainFed, Rate = 110.0 / 12, Uncertain = true },
            ],
            LeadMonths = FoodLead,
        },
        new StockCase
        {
            // The markets are paused at month 60 with thousands in storage: people go a month without food, then starve.
            Name = "Food: stocked, markets paused",
            Kind = "Food",
            Start = 3000,
            Used = _ => 15.0 / Days,
            Makers =
            [
                Maker("Farm A", day => day % (3 * Days) == 3 * Days - 1 ? 28 : 0, 28.0 / 3),
                Maker("Farm B", day => day % (3 * Days) == Days - 1 ? 28 : 0, 28.0 / 3),
            ],
            Reaches = day => day < 60 * Days,
            CauseDay = 60 * Days,
            HarmAfterEmptyMonths = 1,
            LeadMonths = FoodLead,
        },
    ];

    public static IReadOnlyList<double> Speeds { get; } = [1, 3];

    /// <summary>The rain-fed farm's harvests: the days since the last one and its size, repeated (0: the crop was lost).</summary>
    private static readonly (int Gap, double Size)[] s_rainFed =
        [(100, 27), (120, 32), (95, 0), (150, 13), (180, 24), (110, 0), (130, 30), (165, 18)];

    private static readonly Dictionary<int, double> s_rainFedDays = RainFedDays();

    private static double RainFed(int day) => s_rainFedDays.TryGetValue(day, out double size) ? size : 0;

    private static Dictionary<int, double> RainFedDays()
    {
        var days = new Dictionary<int, double>();
        for (int day = -1, i = 0; day < 200 * Days; i++)
        {
            (int gap, double size) = s_rainFed[i % s_rainFed.Length];
            day += gap;
            days[day] = size;
        }

        return days;
    }

    private static MakerCase Maker(string name, Func<int, double> made, double rate) =>
        new MakerCase { Name = name, Made = made, Rate = rate };

    private static InputCase Iron(double start, double rate, Func<int, bool>? working = null, Func<int, bool>? reachable = null) =>
        new InputCase
        {
            Name = "Iron",
            PerUnit = 1,
            Start = start,
            Rate = _ => rate,
            Working = working ?? (_ => true),
            Reachable = reachable ?? (_ => true),
        };

    private static StockCase Maintenance(string name, double parts, double iron, int? partsStop = null) =>
        new StockCase
        {
            Name = name,
            Kind = "Maintenance",
            Start = 2514,
            Capacity = 2640,
            WaitsForRoom = true,
            Used = _ => 263.0 / Days,
            Makers =
            [
                new MakerCase
                {
                    Name = "Maintenance depots",
                    Made = _ => 440.0 / Days,
                    Rate = 440,
                    Inputs =
                    [
                        new InputCase
                        {
                            Name = "Mechanical Parts",
                            PerUnit = 15.0 / 263,
                            Start = parts,
                            Capacity = Math.Max(parts, 450),
                            Rate = _ => 36,
                            OtherUse = _ => 5.7,
                            Working = day => partsStop is not int stop || day < stop,
                            Inputs = [new InputCase { Name = "Iron", PerUnit = 1, Start = iron, Rate = _ => 40.7, OtherUse = _ => 31.8 }],
                        },
                    ],
                },
            ],
            CauseDay = partsStop,
            HarmAfterEmptyMonths = MaintenanceCushion,
            LeadMonths = ShortLead,
        };

    private static StockCase Parts(string name, InputCase iron, int? cause = null) =>
        new StockCase
        {
            Name = name,
            Kind = "Parts",
            Start = 600,
            Capacity = 600,
            WaitsForRoom = true,
            Used = _ => 60.0 / Days,
            Makers = [new MakerCase { Name = "Assemblies", Made = day => day % 10 == 9 ? 30 : 0, Rate = 90, Inputs = [iron] }],
            CauseDay = cause,
            LeadMonths = ShortLead,
        };
}
