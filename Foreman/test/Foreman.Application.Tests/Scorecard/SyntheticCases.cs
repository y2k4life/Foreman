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
            Made = day => day % (6 * Days) == 6 * Days - 1 ? 66 : 0,
            LeadMonths = FoodLead,
        },
        new StockCase
        {
            // Like the save that flickered: two farms out of step, made about 2% over eaten.
            Name = "Food: two farms, near balance",
            Kind = "Food",
            Start = 160,
            Used = _ => 10.8 / Days,
            Made = day => (day % (7 * Days) == 7 * Days - 1 ? 38 : 0) + (day % (5 * Days) == 3 * Days - 1 ? 28 : 0),
            LeadMonths = FoodLead,
        },
        new StockCase
        {
            Name = "Food: harvests slowly losing",
            Kind = "Food",
            Start = 170,
            Used = _ => 10.0 / Days,
            Made = day => day % (6 * Days) == 6 * Days - 1 ? 48 : 0,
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
            Made = _ => 20.0 / Days,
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
            Made = _ => 22.0 / Days,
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
            Made = day => day < 40 * Days ? 25.0 / Days : 0,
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
            Made = day => day % 6 == 5 ? 20 : 0,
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
            Made = day => day % 6 == 5 ? 20 : 0,
            HarmAfterEmptyMonths = MaintenanceCushion,
            LeadMonths = ShortLead,
        },
    ];

    public static IReadOnlyList<double> Speeds { get; } = [1, 3];
}
