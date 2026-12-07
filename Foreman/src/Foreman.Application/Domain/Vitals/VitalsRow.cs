namespace Foreman.Application.Domain.Vitals;

/// <summary>One fixed row of the vitals table.</summary>
public sealed class VitalsRow
{
    public VitalsRow(string area, VitalsLevel level, string status, string why)
    {
        Area = area;
        Level = level;
        Status = status;
        Why = why;
    }

    public string Area { get; }

    public VitalsLevel Level { get; }

    public string Status { get; }

    public string Why { get; }
}
