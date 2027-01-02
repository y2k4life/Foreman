using Foreman.Application.Domain;
using Foreman.Application.Domain.Research;
using Foreman.Application.Machines;

namespace Foreman.Advisor.Extensions;

/// <summary>Paused time in words: the game's states are shares of the time not paused (0.8.9).</summary>
internal static class MachineTimeExtensions
{
    /// <summary>"paused all month", "paused 40%", or empty when it was never paused.</summary>
    public static string PausedNote(double paused, string period = "month") =>
        MachineTime.PausedThroughout(paused) ? $"paused all {period}" : paused > 0 ? $"paused {Planner.Fmt(paused)}%" : "";

    extension(Productivity productivity)
    {
        public bool PausedThroughout => MachineTime.PausedThroughout(productivity.Paused);

        /// <summary>"; paused 40% (the rest of the time: ...)" or empty.</summary>
        public string PausedSuffix => productivity.Paused > 0 && !productivity.PausedThroughout
            ? $"; {PausedNote(productivity.Paused)} (shares above are of the time not paused)" : "";
    }

    extension(LabTime time)
    {
        public bool PausedThroughout => MachineTime.PausedThroughout(time.Paused);
    }
}
