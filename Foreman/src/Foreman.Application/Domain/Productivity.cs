namespace Foreman.Application.Domain;

/// <summary>
/// A machine's time in a period. Working, missing input, full output and cannot work are % of the time not paused (as
/// the game's own bar); <see cref="Paused"/> is % of the whole period (100: paused throughout).
/// </summary>
public sealed class Productivity
{
    public double Working { get; set; }

    public double MissingInput { get; set; }

    public double FullOutput { get; set; }

    public double CannotWork { get; set; }

    public double Paused { get; set; }
}
