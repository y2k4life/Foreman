namespace Foreman.Application.Domain.Power;

public sealed class GeneratorInfo : SimpleInfo
{
    public bool Paused { get; set; }

    public string State { get; set; } = "";

    public int UsedMechKw { get; set; }

    public int MechInputKw { get; set; }

    public int GeneratedKw { get; set; }

    public int MaxKw { get; set; }

    /// <summary>Generation priority as the game shows it, 1-15: the grid draws from the lowest number first (surplus generators before all).</summary>
    public int Priority { get; set; }

    public bool SurplusGenerator { get; set; }
}
