namespace Foreman.Application.Domain.Vitals;

/// <summary>An input as a maker takes it: which one, and how much of it one unit made takes.</summary>
public sealed class VitalsInputUse
{
    /// <summary>The <see cref="VitalsInputNode.Id"/> of the input.</summary>
    public int Input { get; set; }

    public double PerUnit { get; set; }
}
