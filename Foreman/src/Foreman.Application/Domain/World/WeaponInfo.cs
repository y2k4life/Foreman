namespace Foreman.Application.Domain.World;

public sealed class WeaponInfo
{
    public string Part { get; set; } = "";

    public string Name { get; set; } = "";

    public int Damage { get; set; }

    public int Range { get; set; }

    public int AvgDamagePer10Rounds { get; set; }
}
