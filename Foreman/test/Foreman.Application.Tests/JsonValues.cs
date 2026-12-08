using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace Foreman.Application.Tests;

/// <summary>
/// Compares two JSON documents by value: same keys, same array items, numbers equal as numbers (3987 = 3987.0;
/// -0 = 0), strings, booleans and null identical. A different key order is reported too: the source generator keeps
/// Newtonsoft's order. Text differences that are not value differences (number spelling, escapes) are allowed.
/// </summary>
internal static class JsonValues
{
    /// <summary>Parses JSON keeping every string a string (Newtonsoft would turn date-like strings into dates).</summary>
    public static JToken Parse(string json)
    {
        using var reader = new Newtonsoft.Json.JsonTextReader(new StringReader(json)) { DateParseHandling = Newtonsoft.Json.DateParseHandling.None };
        return JToken.Load(reader);
    }

    public static List<string> Compare(JToken core, JToken newtonsoft)
    {
        var problems = new List<string>();
        Walk(core, newtonsoft, "$", problems);
        return problems;
    }

    private static void Walk(JToken a, JToken b, string path, List<string> problems)
    {
        if (problems.Count >= 20)
        {
            return;
        }

        if (a is JObject oa && b is JObject ob)
        {
            List<string> ka = oa.Properties().Select(p => p.Name).ToList();
            List<string> kb = ob.Properties().Select(p => p.Name).ToList();
            if (!ka.OrderBy(k => k, System.StringComparer.Ordinal).SequenceEqual(kb.OrderBy(k => k, System.StringComparer.Ordinal)))
            {
                problems.Add($"{path}: keys {string.Join(",", ka)} vs {string.Join(",", kb)}");
                return;
            }

            if (!ka.SequenceEqual(kb))
            {
                problems.Add($"{path}: key order {string.Join(",", ka)} vs {string.Join(",", kb)}");
            }

            foreach (string key in ka)
            {
                Walk(oa[key]!, ob[key]!, path + "." + key, problems);
            }

            return;
        }

        if (a is JArray aa && b is JArray ab)
        {
            if (aa.Count != ab.Count)
            {
                problems.Add($"{path}: {aa.Count} items vs {ab.Count}");
                return;
            }

            for (int i = 0; i < aa.Count; i++)
            {
                Walk(aa[i], ab[i], $"{path}[{i}]", problems);
            }

            return;
        }

        if (a is JValue va && b is JValue vb)
        {
            bool numbers = (va.Type == JTokenType.Integer || va.Type == JTokenType.Float)
                && (vb.Type == JTokenType.Integer || vb.Type == JTokenType.Float);
            bool same = numbers
                ? (va.Type == JTokenType.Integer && vb.Type == JTokenType.Integer
                    ? Equals(va.Value, vb.Value)
                    : (double)va == (double)vb)
                : va.Type == vb.Type && Equals(va.Value, vb.Value);
            if (!same)
            {
                problems.Add($"{path}: {va.ToString(Newtonsoft.Json.Formatting.None)} vs {vb.ToString(Newtonsoft.Json.Formatting.None)}");
            }

            return;
        }

        problems.Add($"{path}: {a.Type} vs {b.Type}");
    }
}
