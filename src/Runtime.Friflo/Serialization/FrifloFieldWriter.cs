using System.Text.Json;
using Friflo.Engine.ECS;

namespace Runtime.Friflo.Serialization;

public sealed class FrifloFieldWriter
{
    private readonly Utf8JsonWriter _writer;
    private readonly FrifloSerializationRegistry _registry;
    private readonly string _context;

    internal FrifloFieldWriter(Utf8JsonWriter writer, FrifloSerializationRegistry registry, string context)
    {
        _writer = writer;
        _registry = registry;
        _context = context;
    }

    public void WriteString(string fieldKey, string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        _writer.WriteString(fieldKey, value);
    }

    public void WriteNullableString(string fieldKey, string? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteString(fieldKey, value);
        }
    }

    public void WriteInt32(string fieldKey, int value) => _writer.WriteNumber(fieldKey, value);

    public void WriteNullableInt32(string fieldKey, int? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteNumber(fieldKey, value.Value);
        }
    }

    public void WriteInt64(string fieldKey, long value) => _writer.WriteNumber(fieldKey, value);

    public void WriteNullableInt64(string fieldKey, long? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteNumber(fieldKey, value.Value);
        }
    }

    public void WriteByte(string fieldKey, byte value) => _writer.WriteNumber(fieldKey, value);

    public void WriteNullableByte(string fieldKey, byte? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteNumber(fieldKey, value.Value);
        }
    }

    public void WriteSingle(string fieldKey, float value) => _writer.WriteNumber(fieldKey, value);

    public void WriteNullableSingle(string fieldKey, float? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteNumber(fieldKey, value.Value);
        }
    }

    public void WriteDouble(string fieldKey, double value) => _writer.WriteNumber(fieldKey, value);

    public void WriteNullableDouble(string fieldKey, double? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteNumber(fieldKey, value.Value);
        }
    }

    public void WriteDecimal(string fieldKey, decimal value) => _writer.WriteNumber(fieldKey, value);

    public void WriteNullableDecimal(string fieldKey, decimal? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteNumber(fieldKey, value.Value);
        }
    }

    public void WriteBoolean(string fieldKey, bool value) => _writer.WriteBoolean(fieldKey, value);

    public void WriteNullableBoolean(string fieldKey, bool? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteBoolean(fieldKey, value.Value);
        }
    }

    public void WriteGuid(string fieldKey, Guid value) => _writer.WriteString(fieldKey, value.ToString("D"));

    public void WriteNullableGuid(string fieldKey, Guid? value)
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            _writer.WriteString(fieldKey, value.Value.ToString("D"));
        }
    }

    public void WriteEnum<TEnum>(string fieldKey, TEnum value)
        where TEnum : struct, Enum
    {
        var map = _registry.GetEnumMap<TEnum>();
        _writer.WriteString(fieldKey, map.GetKey(value));
    }

    public void WriteNullableEnum<TEnum>(string fieldKey, TEnum? value)
        where TEnum : struct, Enum
    {
        if (value is null)
        {
            _writer.WriteNull(fieldKey);
        }
        else
        {
            var map = _registry.GetEnumMap<TEnum>();
            _writer.WriteString(fieldKey, map.GetKey(value.Value));
        }
    }

    public void WriteEntityId(string fieldKey, Entity target)
    {
        if (target.IsNull)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.MissingTargetEntity,
                $"Cannot serialize null target entity for field '{fieldKey}' at {_context}.");
        }

        _writer.WriteNumber(fieldKey, target.Id);
    }
}
