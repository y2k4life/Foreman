namespace Foreman.Application.Domain;

public sealed class Productivity
{
    public double Working { get; set; }

    public double MissingInput { get; set; }

    public double FullOutput { get; set; }

    public double CannotWork { get; set; }
}
