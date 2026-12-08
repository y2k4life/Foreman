using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Newtonsoft.Json.Serialization;

namespace Foreman.Application.Tests;

/// <summary>
/// The JSON the Foreman writer must match: Newtonsoft with exactly the settings the mod wrote every route with
/// (<c>JsonDefaults.Settings</c> in the mod before the Foreman writer replaced it): camelCase property names and enum
/// values, dictionary keys as they are, null values left out. Newtonsoft is in the tests only.
/// </summary>
internal static class NewtonsoftReference
{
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

    public static string Write(object value) => JsonConvert.SerializeObject(value, Settings);

    public static object Read(string json, Type type) =>
        JsonConvert.DeserializeObject(json, type, Settings) ?? throw new InvalidOperationException("read null");
}
