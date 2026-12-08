using System.Collections.Generic;

namespace Foreman.Application.Domain.Population;

public sealed class HealthInfo
{
    public double LastMonth { get; set; }

    public double ThisMonth { get; set; }

    public string? Disease { get; set; }

    public int? DiseaseMonthsLeft { get; set; }

    public List<HealthCause> Causes { get; set; } = new List<HealthCause>();
}
