using System.Collections.Generic;

namespace Foreman.Application.Domain.Population;

public sealed class PopulationResponse
{
    public int Population { get; set; }

    public int Homeless { get; set; }

    public int HousingCapacity { get; set; }

    public int FreeHousing { get; set; }

    public int PopulationChangeLastMonth { get; set; }

    public int StarvedLastMonth { get; set; }

    public bool Starving { get; set; }

    public int MonthsOfFood { get; set; }

    public int FreeWorkers { get; set; }

    public int FreeWorkersOrMissing { get; set; }

    public int WorkersWithheld { get; set; }

    public int WorkersNeeded { get; set; }

    public int WorkersAssigned { get; set; }

    public List<WorkersInfo>? WorkersByBuilding { get; set; }

    public HealthInfo? Health { get; set; }

    public List<SettlementInfo>? Settlements { get; set; }
}
