using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Foreman.Application.Domain.Settings;
using Foreman.Application.Http;
using Foreman.Application.Vitals;
using Mafi;
using Mafi.Collections;
using Mafi.Collections.ImmutableCollections;
using Mafi.Core.Mods;
using Mafi.Core.WebApi;
using Mafi.Serialization;

namespace Foreman;

/// <summary>
/// Foreman's own settings (the mod's <c>config.json</c>, which the game saves in each save): what they are and the values
/// in use, and changing them. The game's Mods window sets them only before a game starts (a new game, or a save that
/// does not have Foreman yet); for a running save the POST route is the only way. <see cref="ReadVitals"/> turns them
/// into the <see cref="VitalsSettings"/> the vitals route judges by.
/// </summary>
internal sealed class SettingsApi
{
    /// <summary>The setting for <see cref="VitalsSettings.YellowMinutes"/>.</summary>
    internal const string YellowMinutes = "yellowMinutes";

    /// <summary>The setting for <see cref="VitalsSettings.RedMinutes"/>.</summary>
    internal const string RedMinutes = "redMinutes";

    /// <summary>The setting for <see cref="VitalsSettings.AlertsEnabled"/>.</summary>
    internal const string AlertsEnabled = "alertsEnabled";

    private readonly ModJsonConfig _config;

    public SettingsApi(ModJsonConfig config)
    {
        _config = config;
    }

    /// <summary>
    /// The vitals settings in use, read on every call (the values change only when a save loads, and reading them is
    /// cheap); the defaults for any setting the config does not have.
    /// </summary>
    public VitalsSettings ReadVitals() => VitalsSettings.Create(
        _config.GetInt(YellowMinutes, (int)VitalsSettings.DefaultYellowMinutes),
        _config.GetInt(RedMinutes, (int)VitalsSettings.DefaultRedMinutes),
        _config.GetBool(AlertsEnabled, true));

    [WebRoute("/api/v1/mod/foreman/settings", WebRouteStage.Sim, "GET",
        "Foreman: its settings for this save (the mod's config.json, saved in each save): name, kind (number, integer, " +
        "bool, string), description, value and default, min and max, and whether it differs from the default. The game's " +
        "Mods window sets them when a game starts; POST this route to change them later.")]
    private WebRouteResponse Settings(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        return RouteJson.Response(Build(), timer);
    }

    [WebRoute("/api/v1/mod/foreman/settings", WebRouteStage.Sync, "POST",
        "Foreman: changes its settings for this save, e.g. {\"redMinutes\": 45, \"alertsEnabled\": false} with " +
        "Content-Type: application/json. All or nothing: each value is checked like the game's settings screen does " +
        "(type, min, max); any error answers 400 with every problem and changes nothing. The game saves the values with " +
        "the save. Answers like GET. Only Foreman's own settings: nothing in the factory changes.")]
    private WebRouteResponse SetSettings(WebRouteRequest request)
    {
        RouteTimer timer = RouteTimer.Start();

        if (!request.TryCheckParameters(ImmutableArray<string>.Empty, out WebRouteResponse error))
        {
            return error;
        }

        if (!TryReadValues(request.Body, out Dict<string, object> values, out string problem))
        {
            return WebRouteResponse.Error(400, WebErrorCodes.INVALID_REQUEST, problem);
        }

        // Every value checked first, so a bad one changes nothing.
        var errors = new List<string>();
        foreach (KeyValuePair<string, object> value in values)
        {
            if (!_config.Parameters.TryGetValue(value.Key, out ModJsonConfigParam param))
            {
                errors.Add($"Unknown setting '{value.Key}'. Settings: {string.Join(", ", _config.Parameters.Keys.OrderBy(name => name, StringComparer.Ordinal))}.");
            }
            else if (!param.Validate(value.Value, out _, out string invalid))
            {
                errors.Add(invalid);
            }
        }

        if (errors.Count > 0)
        {
            return WebRouteResponse.Error(400, WebErrorCodes.INVALID_REQUEST, string.Join(" ", errors));
        }

        foreach (KeyValuePair<string, object> value in values)
        {
            _config.TrySetValue(value.Key, value.Value, out _);
        }

        Log.Info($"Foreman: settings changed from the web API: {string.Join(", ", values.Select(value => $"{value.Key} = {value.Value}"))}");
        return RouteJson.Response(Build(), timer);
    }

    /// <summary>The body as a JSON object of setting names and values, read with the game's own JSON parser.</summary>
    private static bool TryReadValues(string body, out Dict<string, object> values, out string problem)
    {
        values = null;
        problem = "Send a JSON object of setting names and values, e.g. {\"redMinutes\": 45}.";
        if (string.IsNullOrWhiteSpace(body))
        {
            return false;
        }

        object parsed;
        try
        {
            parsed = new JsonParser().Parse(new StringReader(body));
        }
        catch (Exception ex)
        {
            problem = $"The body is not valid JSON ({ex.Message}). {problem}";
            return false;
        }

        values = parsed as Dict<string, object>;
        return values != null && values.Count > 0;
    }

    private SettingsResponse Build() => new SettingsResponse
    {
        Settings = _config.Parameters.Values
            .OrderBy(param => param.Name, StringComparer.Ordinal)
            .Select(ToSetting)
            .ToList(),
    };

    private static ModSetting ToSetting(ModJsonConfigParam param)
    {
        var setting = new ModSetting
        {
            Name = param.Name,
            Description = param.Description ?? "",
            Changed = !Equals(param.CurrentValue, param.DefaultValue),
        };

        switch (param.DefaultValue)
        {
            case int defaultInt:
                setting.Kind = "integer";
                setting.NumberDefault = defaultInt;
                setting.NumberValue = param.CurrentValue is int valueInt ? valueInt : defaultInt;
                setting.Min = param.Min;
                setting.Max = param.Max;
                break;
            case double defaultNumber:
                setting.Kind = "number";
                setting.NumberDefault = defaultNumber;
                setting.NumberValue = param.CurrentValue is double value ? value : defaultNumber;
                setting.Min = param.Min;
                setting.Max = param.Max;
                break;
            case bool defaultBool:
                setting.Kind = "bool";
                setting.BoolDefault = defaultBool;
                setting.BoolValue = param.CurrentValue is bool valueBool ? valueBool : defaultBool;
                break;
            default:
                setting.Kind = "string";
                setting.TextDefault = param.DefaultValue as string ?? "";
                setting.TextValue = param.CurrentValue as string ?? setting.TextDefault;
                break;
        }

        return setting;
    }
}
