using System.Collections.ObjectModel;
using System.Reflection;
using System.Text;
using Foreman.Application.Json;

namespace Foreman.Application.Tests;

/// <summary>
/// The Foreman JSON writer against Newtonsoft (the mod's settings) on every route case: same values, same key order.
/// </summary>
public class RouteCaseTests
{
    public static TheoryData<string> CaseFiles => new TheoryData<string>(RouteCases.Files);

    [Theory]
    [MemberData(nameof(CaseFiles))]
    public void ForemanWriterMatchesNewtonsoft(string file)
    {
        Assert.True(RouteCases.Types.TryGetValue(file, out Type? type), $"{file} has no response class in RouteCases");
        string text = RouteCases.Read(file);
        object response = NewtonsoftReference.Read(text, type!);

        string newtonsoft = NewtonsoftReference.Write(response);
        var writer = new JsonByteWriter();
        Assert.True(ForemanJson.TryWrite(writer, response), $"ForemanJson.TryWrite does not know {type!.Name}");
        string foreman = Encoding.UTF8.GetString(writer.ToArray());

        Assert.Empty(JsonValues.Compare(JsonValues.Parse(foreman), JsonValues.Parse(newtonsoft)));
        // The case itself reads and writes back whole: the file and its response class agree.
        Assert.Empty(JsonValues.Compare(JsonValues.Parse(newtonsoft), JsonValues.Parse(text)));
    }

    [Fact]
    public void EveryRouteHasACase()
    {
        CustomAttributeData roots = typeof(ForemanJson).GetCustomAttributesData()
            .Single(a => a.AttributeType.Name == "JsonWriterRootsAttribute");
        var rootTypes = ((ReadOnlyCollection<CustomAttributeTypedArgument>)roots.ConstructorArguments[0].Value!)
            .Select(a => (Type)a.Value!).ToHashSet();

        Assert.Equal(rootTypes.OrderBy(t => t.Name), RouteCases.Types.Values.Distinct().OrderBy(t => t.Name));
        Assert.Equal(RouteCases.Types.Keys.OrderBy(x => x, StringComparer.Ordinal), RouteCases.Files);
    }
}
