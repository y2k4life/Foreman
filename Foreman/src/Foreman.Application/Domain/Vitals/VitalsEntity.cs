namespace Foreman.Application.Domain.Vitals;

/// <summary>One building a Vitals card counts: its entity id, for Show on map, and its own state ("Starved on Steel").</summary>
public sealed class VitalsEntity
{
    public int Id { get; set; }

    public string State { get; set; } = "";
}
