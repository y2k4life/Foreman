using System.Collections.Generic;

namespace Foreman.Application.Domain.Settings;

/// <summary>The answer of <c>/api/v1/mod/foreman/settings</c>.</summary>
public sealed class SettingsResponse
{
    public string Note { get; } =
        "Foreman's settings for this save (the mod's config.json, saved with the save). The game's Mods window sets "
        + "them when a game starts or Foreman is added to a save; after that, POST this route (the dashboard's Settings "
        + "page does).";

    public List<ModSetting> Settings { get; set; } = new List<ModSetting>();
}
