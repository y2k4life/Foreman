namespace Foreman.Application.Domain.Research;

/// <summary>Research lab time last month in %: its labels are working, missing input, idle, cannot work.</summary>
public sealed class LabTime
{
    public double Working { get; set; }

    public double MissingInput { get; set; }

    public double Idle { get; set; }

    public double CannotWork { get; set; }

    /// <summary>Time paused in % of the whole month; the other four are % of the time not paused.</summary>
    public double Paused { get; set; }
}
