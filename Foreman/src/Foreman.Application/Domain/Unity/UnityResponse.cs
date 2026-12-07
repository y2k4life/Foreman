using System.Collections.Generic;

namespace Foreman.Application.Domain.Unity;

public sealed class UnityResponse
{
    public bool Available { get; set; }

    public double Stored { get; set; }

    public double Cap { get; set; }

    public double ChangeLastMonth { get; set; }

    public double PossibleChangeLastMonth { get; set; }

    public List<UnityCategory> Generated { get; set; } = new List<UnityCategory>();

    public List<UnityCategory> Consumed { get; set; } = new List<UnityCategory>();
}
