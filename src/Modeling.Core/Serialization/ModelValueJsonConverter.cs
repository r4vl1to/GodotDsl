using System.Text.Json;
using System.Text.Json.Serialization;
using Modeling.Core.Model;

namespace Modeling.Core.Serialization;

internal sealed class ModelValueJsonConverter : JsonConverter<ModelValue>
{
    public override ModelValue? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        return reader.TokenType switch
        {
            JsonTokenType.Null => null,
            JsonTokenType.String => ModelValue.FromString(reader.GetString()!),
            JsonTokenType.True => ModelValue.FromBoolean(true),
            JsonTokenType.False => ModelValue.FromBoolean(false),
            JsonTokenType.Number => ReadNumber(ref reader),
            _ => throw new JsonException($"Unsupported defaultValue token '{reader.TokenType}'. Only JSON primitives (string, number, boolean, null) are supported.")
        };
    }

    public override void Write(Utf8JsonWriter writer, ModelValue value, JsonSerializerOptions options)
    {
        switch (value.Kind)
        {
            case ModelValueKind.String:
                writer.WriteStringValue(value.StringValue);
                break;
            case ModelValueKind.Integer:
                writer.WriteNumberValue(value.IntegerValue!.Value);
                break;
            case ModelValueKind.Float:
                writer.WriteNumberValue(value.FloatValue!.Value);
                break;
            case ModelValueKind.Boolean:
                writer.WriteBooleanValue(value.BooleanValue!.Value);
                break;
            default:
                throw new JsonException($"Unsupported ModelValueKind '{value.Kind}'.");
        }
    }

    private static ModelValue ReadNumber(ref Utf8JsonReader reader)
    {
        if (reader.TryGetInt64(out var intValue))
        {
            return ModelValue.FromInteger(intValue);
        }

        if (reader.TryGetDouble(out var floatValue))
        {
            return ModelValue.FromFloat(floatValue);
        }

        throw new JsonException("Unable to parse numeric defaultValue.");
    }
}
