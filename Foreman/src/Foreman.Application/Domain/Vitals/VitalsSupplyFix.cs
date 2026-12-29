using System.Collections.Generic;

namespace Foreman.Application.Domain.Vitals;

/// <summary>The one thing to do about a supply running out, worked out from the state of the buildings that make it.</summary>
public sealed class VitalsSupplyFix
{
    public VitalsFixAction Action { get; set; }

    public string Building { get; set; } = "";

    public string BuildingName { get; set; } = "";

    /// <summary>The buildings it is about: starved, paused or stopped ones, or how many to add.</summary>
    public int Count { get; set; }

    /// <summary>All the buildings making it.</summary>
    public int? Of { get; set; }

    /// <summary>For <see cref="VitalsFixAction.FeedInput"/>: the input they are starved on.</summary>
    public string? Input { get; set; }

    public string? InputName { get; set; }

    /// <summary>For <see cref="VitalsFixAction.Restore"/>: what to do to start them again ("irrigate it or wait for rain").</summary>
    public string? Reason { get; set; }

    /// <summary>For the storage fixes: the storage (entity id) it is about.</summary>
    public int? Storage { get; set; }

    public string? StorageName { get; set; }

    /// <summary>For <see cref="VitalsFixAction.RaiseKeepFull"/>: its keep-full slider now (trucks bring it up to this), in percent.</summary>
    public int? KeepFullPercent { get; set; }

    /// <summary>For the storage fixes: the buildings that need it ("Diesel generators"); null for vehicles.</summary>
    public string? ConsumerName { get; set; }

    /// <summary>For a group supply: the member to make more of.</summary>
    public string? Product { get; set; }

    public string? ProductName { get; set; }

    /// <summary>The buildings it is about (the <see cref="Count"/> of them), for Show on map; null for buildings still to add.</summary>
    public List<VitalsEntity>? Entities { get; set; }
}
