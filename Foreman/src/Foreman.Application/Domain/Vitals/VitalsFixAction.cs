namespace Foreman.Application.Domain.Vitals;

/// <summary>What a supply's fix asks for.</summary>
public enum VitalsFixAction
{
    /// <summary>The makers are starved on an input: get more of it to them.</summary>
    FeedInput,

    /// <summary>Some makers are paused.</summary>
    Unpause,

    /// <summary>Some makers stopped (broken, no workers, no power, no water, low fertility).</summary>
    Restore,

    /// <summary>The makers work flat out: build more.</summary>
    AddBuildings,

    /// <summary>Nothing makes it yet.</summary>
    Build,
}
