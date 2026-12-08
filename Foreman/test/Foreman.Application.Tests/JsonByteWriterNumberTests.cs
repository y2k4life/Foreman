using System.Globalization;
using System.Text;
using Foreman.Application.Json;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace Foreman.Application.Tests;

/// <summary>
/// Numbers through the Foreman JSON writer: every double reads back as exactly the same double (the text may be
/// shorter than Newtonsoft's, e.g. 3987 for 3987.0), NaN and infinities are written as Newtonsoft writes them, and
/// integers are exact.
/// </summary>
public class JsonByteWriterNumberTests
{
    public static TheoryData<double> AwkwardDoubles => new TheoryData<double>
    {
        0.0, -0.0, 0.1, 0.2, 0.3, 1.0 / 3, 2.0 / 3, 1e30, -1e30, 1e-7, -1e-7, 1e21, 1e22, 123456789.123, 3987.0,
        0.5, 100.0 / 60, 33.333333333333336, double.Epsilon, -double.Epsilon, double.MaxValue, double.MinValue,
        2.2250738585072014e-308, 9007199254740993, 4.35, 1234.5678,
    };

    [Theory]
    [MemberData(nameof(AwkwardDoubles))]
    public void AwkwardDoubleReadsBackTheSame(double value) => AssertReadsBack(value);

    [Fact]
    public void EveryNumberInTheRouteCasesReadsBackTheSame()
    {
        var values = new List<double>();
        foreach (string file in RouteCases.Files)
        {
            Collect(JsonValues.Parse(RouteCases.Read(file)), values);
        }

        Assert.True(values.Count > 1000, $"only {values.Count} numbers found");
        foreach (double value in values)
        {
            AssertReadsBack(value);
        }
    }

    [Fact]
    public void RandomDoublesReadBackTheSame()
    {
        // Any bit pattern, so Grisu3's rare give-up path (then ToString("G17")) is taken too.
        var random = new Random(20261207);
        var bits = new byte[8];
        int checkedCount = 0;
        while (checkedCount < 100_000)
        {
            random.NextBytes(bits);
            double value = BitConverter.ToDouble(bits, 0);
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                continue;
            }

            AssertReadsBack(value);
            checkedCount++;
        }
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void NotANumberIsWrittenAsNewtonsoftWritesIt(double value)
    {
        Assert.Equal(NewtonsoftReference.Write(new[] { value }), Write(w => w.Number(value)));
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(1L)]
    [InlineData(-1L)]
    [InlineData(9L)]
    [InlineData(10L)]
    [InlineData(99L)]
    [InlineData(100L)]
    [InlineData(-100L)]
    [InlineData(1234567890L)]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    [InlineData(long.MaxValue)]
    [InlineData(long.MinValue)]
    public void IntegerIsExact(long value)
    {
        Assert.Equal("[" + value.ToString(CultureInfo.InvariantCulture) + "]", Write(w => w.Number(value)));
    }

    [Fact]
    public void GrowsPastItsBuffer()
    {
        var writer = new JsonByteWriter(16);
        writer.StartArray();
        for (int i = 0; i < 10_000; i++)
        {
            writer.Number(i / 7.0);
            writer.Number((long)i * 1_000_003);
        }

        writer.EndArray();

        JArray read = JArray.Parse(Encoding.UTF8.GetString(writer.ToArray()));
        Assert.Equal(20_000, read.Count);
        Assert.Equal(9_999 / 7.0, (double)read[19_998]);
        Assert.Equal(9_999L * 1_000_003, (long)read[19_999]);
    }

    private static void AssertReadsBack(double value)
    {
        string json = Write(w => w.Number(value));
        string text = json.Substring(1, json.Length - 2);
        double back = double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

        // -0 may come out as 0; JSON readers treat them as the same number.
        Assert.True(back.Equals(value) || (back == 0 && value == 0), $"{value:R} written as {text}, read back as {back:R}");
        Assert.Equal(value, JsonConvert.DeserializeObject<double[]>(json)![0]);
    }

    private static string Write(Action<JsonByteWriter> write)
    {
        var writer = new JsonByteWriter();
        writer.StartArray();
        write(writer);
        writer.EndArray();
        return Encoding.UTF8.GetString(writer.ToArray());
    }

    private static void Collect(JToken token, List<double> values)
    {
        if (token is JValue { Type: JTokenType.Float or JTokenType.Integer } number)
        {
            values.Add((double)number);
        }

        foreach (JToken child in token.Children())
        {
            Collect(child, values);
        }
    }
}
