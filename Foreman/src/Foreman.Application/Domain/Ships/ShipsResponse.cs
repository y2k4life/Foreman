using System.Collections.Generic;

namespace Foreman.Application.Domain.Ships;

public sealed class ShipsResponse
{
    public string Note { get; set; } = "times in game months, rates per month; a ship on a mine or oil rig departs only when it can fill its hold";

    public List<ShipInfo> Ships { get; set; } = new List<ShipInfo>();

    public List<DepotInfo> Depots { get; set; } = new List<DepotInfo>();

    public List<MineInfo> Mines { get; set; } = new List<MineInfo>();
}
