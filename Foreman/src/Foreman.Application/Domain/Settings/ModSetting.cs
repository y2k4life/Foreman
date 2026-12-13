namespace Foreman.Application.Domain.Settings;

/// <summary>
/// One of the mod's settings (the game's <c>ModJsonConfigParam</c>, from <c>config.json</c>, saved in each save). Each
/// kind has its own value fields: numbers and integers <see cref="NumberValue"/>, on/off <see cref="BoolValue"/>, text
/// <see cref="TextValue"/>.
/// </summary>
public sealed class ModSetting
{
    public string Name { get; set; } = "";

    /// <summary><c>number</c>, <c>integer</c>, <c>bool</c> or <c>string</c>.</summary>
    public string Kind { get; set; } = "";

    public string Description { get; set; } = "";

    public double? NumberValue { get; set; }

    public double? NumberDefault { get; set; }

    /// <summary>The lowest number the game accepts, if any.</summary>
    public double? Min { get; set; }

    /// <summary>The highest number the game accepts, if any.</summary>
    public double? Max { get; set; }

    public bool? BoolValue { get; set; }

    public bool? BoolDefault { get; set; }

    public string? TextValue { get; set; }

    public string? TextDefault { get; set; }

    /// <summary>Whether the value differs from the default.</summary>
    public bool Changed { get; set; }
}
