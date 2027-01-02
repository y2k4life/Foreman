namespace Foreman.Application.Domain.World;

/// <summary>An enemy the game knows (<c>IsEnemyKnown</c>, or the location explored); one it does not know is left out.</summary>
public sealed class EnemyInfo
{
    /// <summary>Always true since the route leaves unknown enemies out; kept for clients that read it.</summary>
    public bool Known { get; set; }

    public int? BattleScore { get; set; }

    public int? Hp { get; set; }

    public int? Ships { get; set; }
}
