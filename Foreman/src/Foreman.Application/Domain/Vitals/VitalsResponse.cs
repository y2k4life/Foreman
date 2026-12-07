using System.Collections.Generic;
using Foreman.Application.Domain.Population;
using Foreman.Application.Domain.Unity;

namespace Foreman.Application.Domain.Vitals;

/// <summary>The answer of <c>/api/v1/mod/foreman/vitals</c>.</summary>
public sealed class VitalsResponse
{
    public string Note { get; } =
        "Rates per game month (1 month = 1 minute). Levels: critical = act now, watch = going the wrong way, ok.";

    public List<VitalsRow> Rows { get; set; } = new List<VitalsRow>();

    public string Verdict { get; set; } = "";

    public List<FoodBalance> Foods { get; set; } = new List<FoodBalance>();

    public HealthInfo? Health { get; set; }

    public UnityResponse? Unity { get; set; }

    public VitalsThresholds Thresholds { get; set; } = new VitalsThresholds();
}
