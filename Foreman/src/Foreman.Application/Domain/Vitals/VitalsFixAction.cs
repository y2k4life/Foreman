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

    /// <summary>
    /// Makers of it are placed but not built: finish them (<c>Count</c> placed, <c>Of</c> with the built ones);
    /// <c>Reason</c> says how many more to build when they do not close the gap.
    /// </summary>
    FinishBuilding,

    /// <summary>
    /// Made but not taken away (the maker is full of it) while it runs short where it is needed, and no storage
    /// feeds the buildings that need it: add one by them and raise its keep-full slider, so trucks bring it.
    /// </summary>
    AddStorage,

    /// <summary>As <see cref="AddStorage"/>, but a storage feeds them: raise its keep-full slider.</summary>
    RaiseKeepFull,

    /// <summary>The storage the maker fills is full and nothing takes from it: connect it, or let trucks take from it.</summary>
    StorageFull,
}
