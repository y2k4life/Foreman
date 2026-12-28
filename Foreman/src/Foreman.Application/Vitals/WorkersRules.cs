using Foreman.Application.Domain.Vitals;

namespace Foreman.Application.Vitals;

/// <summary>
/// Workers held back from work (agreed 2026-12-27, from game 0.8.9). The game keeps two numbers: people withheld by
/// starvation (<c>SettlementsManager.NumberOfStarvingPopsWithheld</c>, only with the difficulty setting "withhold
/// workers on starvation"; otherwise the starving die, which the Food row covers), and workers withheld by the
/// Quarantine edict (<c>WorkersManager.NumberOfWorkersWithheld</c>). Foreman read the second and called it starvation.
/// </summary>
public static class WorkersRules
{
    /// <summary>
    /// The level and reason for workers held back, or null when none are. Starvation is critical: it is food running
    /// out reaching the workers. The Quarantine edict is the player's own choice, so it is watch; buildings that then
    /// lose their workers make the row critical through the missing workers.
    /// </summary>
    public static (VitalsLevel Level, string Why)? Withheld(int starving, int quarantine)
    {
        if (starving > 0)
        {
            string also = quarantine > 0 ? $"; {quarantine} more held back by the Quarantine edict" : "";
            return (VitalsLevel.Critical, $"{starving} workers held back by starvation: fix Food first (see the Food row){also}");
        }

        if (quarantine > 0)
        {
            return (VitalsLevel.Watch, $"{quarantine} workers held back by the Quarantine edict");
        }

        return null;
    }
}
