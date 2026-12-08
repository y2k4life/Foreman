namespace Foreman.Application.Domain.World;

public sealed class EnemyInfo
{
    public bool Known { get; set; }

    public int? BattleScore { get; set; }

    public int? Hp { get; set; }

    public int? Ships { get; set; }
}
