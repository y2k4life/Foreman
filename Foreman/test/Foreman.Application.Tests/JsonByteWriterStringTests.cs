using System.Text;
using Foreman.Application.Json;
using Newtonsoft.Json;

namespace Foreman.Application.Tests;

/// <summary>
/// Strings through the Foreman JSON writer: anything a player can type into a building name must come out as valid
/// JSON that reads back as the same text (Newtonsoft reads it here), with the characters JSON or browsers choke on
/// escaped.
/// </summary>
public class JsonByteWriterStringTests
{
    public static TheoryData<string> Texts()
    {
        var data = new TheoryData<string>
        {
            "",
            "plain",
            "quote \" and backslash \\ and slash /",
            "tab\t newline\n return\r backspace\b formfeed\f",
            "delete \u007f next line \u0085 line \u2028 paragraph \u2029",
            "accents \u00e9\u00fc\u00f1, CJK \u4e2d\u6587, Cyrillic \u0416, Arabic \u0639",
            "emoji \U0001F682\U0001F3ED and a flag \U0001F1E9\U0001F1EA",
            "Quote \" back\\slash tab\t ctrl\u0001 emoji \U0001F682 line\u2028sep \u00e9\u4e2d",
        };
        for (char c = '\u0000'; c < ' '; c++)
        {
            data.Add($"control {(int)c} [{c}]");
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void StringReadsBackAsTheSameText(string text)
    {
        Assert.Equal(text, JsonConvert.DeserializeObject<string[]>(WriteString(text))![0]);
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void EncodeStringGivesTheSameBytesAsString(string text)
    {
        // The generated source writes constant values (enum names) from bytes encoded once with EncodeString.
        Assert.Equal(WriteString(text), "[" + Encoding.UTF8.GetString(JsonByteWriter.EncodeString(text)) + "]");
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void NameReadsBackAsTheSameText(string text)
    {
        var writer = new JsonByteWriter();
        writer.StartObject();
        writer.Name(text);
        writer.Number(1);
        writer.EndObject();

        var read = JsonConvert.DeserializeObject<Dictionary<string, int>>(Encoding.UTF8.GetString(writer.ToArray()))!;
        Assert.Equal(text, Assert.Single(read).Key);
    }

    [Theory]
    [MemberData(nameof(Texts))]
    public void CharactersThatBreakJsonOrScriptsAreEscaped(string text)
    {
        string json = WriteString(text);

        Assert.DoesNotContain(json, c => c < ' ' || c == '\u007f' || c == '\u0085' || c == '\u2028' || c == '\u2029');
    }

    // Built at run time: an attribute argument ([InlineData]) is stored as UTF-8 in the compiled test, which cannot
    // hold a lone surrogate, so the compiler would have broken the input before the writer saw it.
    public static TheoryData<string, string, string> BrokenSurrogates()
    {
        string high = ((char)0xD800).ToString();
        string low = ((char)0xDC00).ToString();
        string pair = char.ConvertFromUtf32(0x1F682);
        string replacement = ((char)0xFFFD).ToString();
        // The first value names the case: the runner tells rows apart by their data, and it would see every lone
        // surrogate as the same U+FFFD.
        return new TheoryData<string, string, string>
        {
            { "lone high", high, replacement },
            { "lone low", low, replacement },
            { "high inside", "a" + high + "b", "a" + replacement + "b" },
            { "high at the end", "end" + high, "end" + replacement },
            { "low before high", low + high, replacement + replacement },
            { "pair then low", "ok " + pair + " then " + pair[1], "ok " + pair + " then " + replacement },
        };
    }

    [Theory]
    [MemberData(nameof(BrokenSurrogates))]
    public void BrokenSurrogateBecomesReplacementCharacter(string name, string text, string expected)
    {
        Assert.True(expected == JsonConvert.DeserializeObject<string[]>(WriteString(text))![0], name);
    }

    [Fact]
    public void NullStringIsNull()
    {
        var writer = new JsonByteWriter();
        writer.String(null);

        Assert.Equal("null", Encoding.UTF8.GetString(writer.ToArray()));
    }

    [Fact]
    public void GrowsPastItsBuffer()
    {
        string text = string.Concat(Enumerable.Repeat("long \u4e2d \U0001F682 \"\u2028 ", 20_000));
        var writer = new JsonByteWriter(16);
        writer.StartArray();
        writer.String(text);
        writer.String(text);
        writer.EndArray();

        Assert.Equal(new[] { text, text }, JsonConvert.DeserializeObject<string[]>(Encoding.UTF8.GetString(writer.ToArray())));
    }

    [Fact]
    public void ResetStartsAnEmptyDocument()
    {
        var writer = new JsonByteWriter();
        writer.StartArray();
        writer.String("first");
        writer.EndArray();
        writer.Reset();
        writer.StartArray();
        writer.String("second");
        writer.EndArray();

        Assert.Equal("[\"second\"]", Encoding.UTF8.GetString(writer.ToArray()));
    }

    private static string WriteString(string text)
    {
        var writer = new JsonByteWriter();
        writer.StartArray();
        writer.String(text);
        writer.EndArray();
        return Encoding.UTF8.GetString(writer.ToArray());
    }
}
