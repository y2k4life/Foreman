using Mafi.Core.WebApi;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Foreman;

/// <summary>
/// The one set of JSON settings every route writes with. Property names come out in camelCase from the naming
/// strategy, so the models in <c>Foreman.Application.Domain</c> need <see cref="JsonPropertyAttribute"/> only where the JSON
/// name is not the camelCase of the property name.
/// </summary>
internal static class JsonDefaults
{
    /// <summary>
    /// camelCase property names and enum values; dictionary keys (product and state ids) stay as they are; null
    /// values are left out. Shared, so Newtonsoft builds each type's contract once rather than on every request.
    /// </summary>
    public static readonly JsonSerializerSettings Settings = new JsonSerializerSettings
    {
        ContractResolver = new DefaultContractResolver
        {
            NamingStrategy = new CamelCaseNamingStrategy
            {
                ProcessDictionaryKeys = false,
                OverrideSpecifiedNames = false,
            },
        },
        Converters = { new StringEnumConverter(new CamelCaseNamingStrategy()) },
        NullValueHandling = NullValueHandling.Ignore,
        Formatting = Formatting.None,
    };

    /// <summary>Writes the value as JSON with <see cref="Settings"/>.</summary>
    public static string Serialize(object value) => JsonConvert.SerializeObject(value, Settings);

    /// <summary>A JSON response of the value written with <see cref="Settings"/>.</summary>
    public static WebRouteResponse Response(object value) => WebRouteResponse.Json(Serialize(value));
}
