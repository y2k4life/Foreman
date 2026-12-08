using System.Text.Json;
using System.Text.Json.Serialization;
using Foreman.Application.Domain.Game;

namespace Foreman.Advisor;

/// <summary>Reads a <see cref="ProductStat"/>: one number for a level, an array by period for a flow.</summary>
public sealed class ProductStatConverter : JsonConverter<ProductStat>
{
    public override ProductStat Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.StartArray)
        {
            long[] flow = JsonSerializer.Deserialize<long[]>(ref reader, options) ?? [];
            return new ProductStat { IsFlow = true, Flow = flow };
        }

        return new ProductStat { Level = reader.GetInt64() };
    }

    public override void Write(Utf8JsonWriter writer, ProductStat value, JsonSerializerOptions options)
    {
        if (value.IsFlow)
        {
            JsonSerializer.Serialize(writer, value.Flow, options);
        }
        else
        {
            writer.WriteNumberValue(value.Level);
        }
    }
}
