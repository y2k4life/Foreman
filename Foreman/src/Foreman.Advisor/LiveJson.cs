using System.Text.Json;
using System.Text.Json.Serialization;

namespace Foreman.Advisor;

/// <summary>
/// How the advisor reads the game's and Foreman's JSON: camelCase names (as both write them), enums as camelCase
/// strings, dictionary keys as they are, and the game's stats through <see cref="ProductStatConverter"/>. One shared
/// instance, so System.Text.Json builds each type's contract once.
/// </summary>
internal static class LiveJson
{
    public static JsonSerializerOptions Options { get; } = new JsonSerializerOptions(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase), new ProductStatConverter() },
    };
}
