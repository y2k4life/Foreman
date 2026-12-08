using System.Text;
using System.Text.Json;
using Foreman.Application.Json;
using Foreman.Application.Tests;

namespace Foreman.Advisor.Tests;

/// <summary>
/// The advisor reads what the mod's Foreman JSON writer writes: every route case, read with the advisor's own options
/// (<see cref="LiveJson.Options"/>, System.Text.Json), loses nothing.
/// </summary>
public class ForemanJsonReadTests
{
    public static TheoryData<string> CaseFiles => new TheoryData<string>(RouteCases.Files);

    [Theory]
    [MemberData(nameof(CaseFiles))]
    public void AdvisorReadsTheForemanWriter(string file)
    {
        Type type = RouteCases.Types[file];
        string text = RouteCases.Read(file);
        string first = Write(Read(text, type));

        // Nothing lost in the advisor's reading: the case is the whole answer, so a property the advisor cannot read
        // would be missing here.
        Assert.Empty(JsonValues.Compare(JsonValues.Parse(first), JsonValues.Parse(text)));

        // The writer's own output (its escapes, number spelling, "NaN") reads back to the same text.
        string second = Write(Read(first, type));
        Assert.Equal(first, second);
    }

    private static object Read(string json, Type type) =>
        JsonSerializer.Deserialize(json, type, LiveJson.Options) ?? throw new InvalidOperationException("read null");

    private static string Write(object value)
    {
        var writer = new JsonByteWriter();
        Assert.True(ForemanJson.TryWrite(writer, value), $"ForemanJson.TryWrite does not know {value.GetType().Name}");
        return Encoding.UTF8.GetString(writer.ToArray());
    }
}
