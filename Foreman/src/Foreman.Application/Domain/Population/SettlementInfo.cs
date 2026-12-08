using System.Collections.Generic;

namespace Foreman.Application.Domain.Population;

public sealed class SettlementInfo
{
    public int Id { get; set; }

    public int Population { get; set; }

    public int HousingCapacity { get; set; }

    public int FreeHousing { get; set; }

    public bool Starving { get; set; }

    public int StarvedLastMonth { get; set; }

    public int MonthsOfFood { get; set; }

    public double Landfill { get; set; }

    public int LandfillLimit { get; set; }

    public double WastePenalty { get; set; }

    public List<HousingInfo> Housing { get; set; } = new List<HousingInfo>();

    public List<FoodInfo> Foods { get; set; } = new List<FoodInfo>();

    public List<NeedInfo> Needs { get; set; } = new List<NeedInfo>();
}
