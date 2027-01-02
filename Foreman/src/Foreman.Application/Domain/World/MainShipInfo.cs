using System.Collections.Generic;

namespace Foreman.Application.Domain.World;

public sealed class MainShipInfo
{
    public int Id { get; set; }

    public string? Title { get; set; }

    public string? Status { get; set; }

    public int? LocationId { get; set; }

    /// <summary>Where the game's map draws the ship, also while it sails (x to the right, y up).</summary>
    public double X { get; set; }

    public double Y { get; set; }

    public bool AtHome { get; set; }

    public bool AtWorld { get; set; }

    public bool Docked { get; set; }

    public bool InBattle { get; set; }

    public bool Exploring { get; set; }

    public int? ExplorationProgress { get; set; }

    public int Hp { get; set; }

    public int MaxHp { get; set; }

    public int MinOperableHp { get; set; }

    public int Fuel { get; set; }

    public int FuelCapacity { get; set; }

    public string? FuelProduct { get; set; }

    public int CrewRequired { get; set; }

    public bool HasCrew { get; set; }

    public int BattleScore { get; set; }

    public List<WeaponInfo> Weapons { get; set; } = new List<WeaponInfo>();

    public List<string> Parts { get; set; } = new List<string>();

    public List<Amount> Cargo { get; set; } = new List<Amount>();
}
