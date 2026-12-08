using System.Collections.Generic;

namespace Foreman.Application.Domain.Power;

public sealed class ShaftInfo
{
    public int Id { get; set; }

    public bool Connected { get; set; }

    public double ChargePct { get; set; }

    public double InputScalePct { get; set; }

    public double OutputScalePct { get; set; }

    public double UtilizationPct { get; set; }

    public bool InputAllowed { get; set; }

    public bool OutputAllowed { get; set; }

    public int StoredKw { get; set; }

    public int StoreCapacityKw { get; set; }

    public int Buildings { get; set; }

    public int TurbinesKw { get; set; }

    public int TurbinesMaxKw { get; set; }

    public int GeneratorsMechKw { get; set; }

    public int GeneratorsMaxKw { get; set; }

    public int GeneratedKw { get; set; }

    public List<TurbineInfo> Turbines { get; set; } = new List<TurbineInfo>();

    public List<GeneratorInfo> Generators { get; set; } = new List<GeneratorInfo>();

    public List<SimpleInfo> Flywheels { get; set; } = new List<SimpleInfo>();
}
