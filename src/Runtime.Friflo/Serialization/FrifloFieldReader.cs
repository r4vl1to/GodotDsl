using System.Text.Json;

namespace Runtime.Friflo.Serialization;

public sealed class FrifloFieldReader
{
    private readonly Dictionary<string, JsonElement> _fields;
    private readonly HashSet<string> _consumedKeys = new(StringComparer.Ordinal);
    private readonly FrifloSerializationRegistry _registry;
    private readonly IReadOnlySet<int> _validEntityIds;
    private readonly string _context;

    internal FrifloFieldReader(
        JsonElement objectElement,
        FrifloSerializationRegistry registry,
        IReadOnlySet<int> validEntityIds,
        string context)
    {
        if (objectElement.ValueKind != JsonValueKind.Object)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidFieldType,
                $"Expected a JSON object at {context}, found {objectElement.ValueKind}.");
        }

        _registry = registry;
        _validEntityIds = validEntityIds;
        _context = context;
        _fields = new Dictionary<string, JsonElement>(StringComparer.Ordinal);

        foreach (var prop in objectElement.EnumerateObject())
        {
            if (!_fields.TryAdd(prop.Name, prop.Value))
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.InvalidJson,
                    $"Duplicate field '{prop.Name}' at {context}.");
            }
        }
    }

    public string ReadString(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.String)
        {
            throw InvalidType(fieldKey, "string", element.ValueKind);
        }

        return element.GetString()!;
    }

    public string ReadString(string fieldKey, string defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            throw InvalidType(fieldKey, "string", element.ValueKind);
        }

        return element.GetString()!;
    }

    public string? ReadNullableString(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            throw InvalidType(fieldKey, "string or null", element.ValueKind);
        }

        return element.GetString();
    }

    public int ReadInt32(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int value))
        {
            throw InvalidType(fieldKey, "int32", element.ValueKind);
        }

        return value;
    }

    public int ReadInt32(string fieldKey, int defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int value))
        {
            throw InvalidType(fieldKey, "int32", element.ValueKind);
        }

        return value;
    }

    public int? ReadNullableInt32(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int value))
        {
            throw InvalidType(fieldKey, "int32 or null", element.ValueKind);
        }

        return value;
    }

    public long ReadInt64(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out long value))
        {
            throw InvalidType(fieldKey, "int64", element.ValueKind);
        }

        return value;
    }

    public long ReadInt64(string fieldKey, long defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out long value))
        {
            throw InvalidType(fieldKey, "int64", element.ValueKind);
        }

        return value;
    }

    public long? ReadNullableInt64(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out long value))
        {
            throw InvalidType(fieldKey, "int64 or null", element.ValueKind);
        }

        return value;
    }

    public byte ReadByte(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetByte(out byte value))
        {
            throw InvalidType(fieldKey, "byte", element.ValueKind);
        }

        return value;
    }

    public byte ReadByte(string fieldKey, byte defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetByte(out byte value))
        {
            throw InvalidType(fieldKey, "byte", element.ValueKind);
        }

        return value;
    }

    public byte? ReadNullableByte(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetByte(out byte value))
        {
            throw InvalidType(fieldKey, "byte or null", element.ValueKind);
        }

        return value;
    }

    public float ReadSingle(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetSingle(out float value))
        {
            throw InvalidType(fieldKey, "float", element.ValueKind);
        }

        return value;
    }

    public float ReadSingle(string fieldKey, float defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetSingle(out float value))
        {
            throw InvalidType(fieldKey, "float", element.ValueKind);
        }

        return value;
    }

    public float? ReadNullableSingle(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetSingle(out float value))
        {
            throw InvalidType(fieldKey, "float or null", element.ValueKind);
        }

        return value;
    }

    public double ReadDouble(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out double value))
        {
            throw InvalidType(fieldKey, "double", element.ValueKind);
        }

        return value;
    }

    public double ReadDouble(string fieldKey, double defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out double value))
        {
            throw InvalidType(fieldKey, "double", element.ValueKind);
        }

        return value;
    }

    public double? ReadNullableDouble(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out double value))
        {
            throw InvalidType(fieldKey, "double or null", element.ValueKind);
        }

        return value;
    }

    public decimal ReadDecimal(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDecimal(out decimal value))
        {
            throw InvalidType(fieldKey, "decimal", element.ValueKind);
        }

        return value;
    }

    public decimal ReadDecimal(string fieldKey, decimal defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDecimal(out decimal value))
        {
            throw InvalidType(fieldKey, "decimal", element.ValueKind);
        }

        return value;
    }

    public decimal? ReadNullableDecimal(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.Number || !element.TryGetDecimal(out decimal value))
        {
            throw InvalidType(fieldKey, "decimal or null", element.ValueKind);
        }

        return value;
    }

    public bool ReadBoolean(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw InvalidType(fieldKey, "boolean", element.ValueKind);
        }

        return element.GetBoolean();
    }

    public bool ReadBoolean(string fieldKey, bool defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw InvalidType(fieldKey, "boolean", element.ValueKind);
        }

        return element.GetBoolean();
    }

    public bool? ReadNullableBoolean(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            throw InvalidType(fieldKey, "boolean or null", element.ValueKind);
        }

        return element.GetBoolean();
    }

    public Guid ReadGuid(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.String || !Guid.TryParse(element.GetString(), out var value))
        {
            throw InvalidType(fieldKey, "guid string", element.ValueKind);
        }

        return value;
    }

    public Guid ReadGuid(string fieldKey, Guid defaultValue)
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.String || !Guid.TryParse(element.GetString(), out var value))
        {
            throw InvalidType(fieldKey, "guid string", element.ValueKind);
        }

        return value;
    }

    public Guid? ReadNullableGuid(string fieldKey)
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.String || !Guid.TryParse(element.GetString(), out var value))
        {
            throw InvalidType(fieldKey, "guid string or null", element.ValueKind);
        }

        return value;
    }

    public TEnum ReadEnum<TEnum>(string fieldKey)
        where TEnum : struct, Enum
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.String)
        {
            throw InvalidType(fieldKey, $"enum '{typeof(TEnum).Name}' string", element.ValueKind);
        }

        var map = _registry.GetEnumMap<TEnum>();
        return map.Parse(element.GetString()!, $"{_context}.{fieldKey}");
    }

    public TEnum ReadEnum<TEnum>(string fieldKey, TEnum defaultValue)
        where TEnum : struct, Enum
    {
        if (!TryGetElement(fieldKey, out var element))
        {
            return defaultValue;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            throw InvalidType(fieldKey, $"enum '{typeof(TEnum).Name}' string", element.ValueKind);
        }

        var map = _registry.GetEnumMap<TEnum>();
        return map.Parse(element.GetString()!, $"{_context}.{fieldKey}");
    }

    public TEnum? ReadNullableEnum<TEnum>(string fieldKey)
        where TEnum : struct, Enum
    {
        if (!TryGetElement(fieldKey, out var element) || element.ValueKind == JsonValueKind.Null)
        {
            return null;
        }

        if (element.ValueKind != JsonValueKind.String)
        {
            throw InvalidType(fieldKey, $"enum '{typeof(TEnum).Name}' string or null", element.ValueKind);
        }

        var map = _registry.GetEnumMap<TEnum>();
        return map.Parse(element.GetString()!, $"{_context}.{fieldKey}");
    }

    public int ReadEntityId(string fieldKey)
    {
        var element = GetRequiredElement(fieldKey);
        if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt32(out int entityId))
        {
            throw InvalidType(fieldKey, "positive entity id (int32)", element.ValueKind);
        }

        if (entityId <= 0 || !_validEntityIds.Contains(entityId))
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.MissingTargetEntity,
                $"Referenced target entity id '{entityId}' at {_context}.{fieldKey} does not exist in the save document.");
        }

        return entityId;
    }

    internal void EnsureNoUnknownFields()
    {
        foreach (var key in _fields.Keys)
        {
            if (!_consumedKeys.Contains(key))
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.UnknownFieldKey,
                    $"Unknown field '{key}' at {_context}.");
            }
        }
    }

    private bool TryGetElement(string fieldKey, out JsonElement element)
    {
        _consumedKeys.Add(fieldKey);
        return _fields.TryGetValue(fieldKey, out element);
    }

    private JsonElement GetRequiredElement(string fieldKey)
    {
        _consumedKeys.Add(fieldKey);
        if (!_fields.TryGetValue(fieldKey, out var element))
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.MissingRequiredField,
                $"Missing required field '{fieldKey}' at {_context}.");
        }

        return element;
    }

    private FrifloSerializationException InvalidType(string fieldKey, string expected, JsonValueKind actual) =>
        new(
            FrifloSerializationErrorKind.InvalidFieldType,
            $"Expected {expected} for field '{fieldKey}' at {_context}, found {actual}.");
}
