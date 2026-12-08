using Foreman.Application.Domain.Ships;

namespace Foreman.Advisor.Extensions;

internal static class ShipsExtensions
{
    extension(ShipInfo ship)
    {
        public string Label => Labels.Of(ship.Title, ship.Name, ship.Id);

        /// <summary>Hold space for a product, over all its cargo modules.</summary>
        public double Hold(string product) => ship.Cargo.Where(cargo => cargo.Product == product).Sum(cargo => cargo.Capacity);

        public double OnBoard(string product) => ship.Cargo.Where(cargo => cargo.Product == product).Sum(cargo => cargo.Quantity);
    }

    extension(DepotInfo depot)
    {
        public string Label => Labels.Of(depot.Title, depot.Name, depot.Id);
    }

    extension(MineInfo mine)
    {
        public string Label => Labels.Of(mine.Title, mine.Name, mine.Id);

        public bool Producing => mine.Repaired && !mine.Paused;
    }
}
