namespace Foreman.Application.Domain.Vitals;

/// <summary>How urgent a vitals row is. Ordered, so the worst of two levels is the larger one.</summary>
public enum VitalsLevel
{
    /// <summary>Nothing to do.</summary>
    Ok,

    /// <summary>Going the wrong way: fix it before it becomes critical.</summary>
    Watch,

    /// <summary>Act now: this can cascade into a death spiral.</summary>
    Critical,
}
