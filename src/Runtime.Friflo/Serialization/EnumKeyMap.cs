namespace Runtime.Friflo.Serialization;

public interface IEnumKeyMap
{
    string SerializationKey { get; }

    Type EnumType { get; }
}

public sealed class EnumKeyMap<TEnum> : IEnumKeyMap
    where TEnum : struct, Enum
{
    private readonly Dictionary<TEnum, string> _valueToKey = new();
    private readonly Dictionary<string, TEnum> _keyOrAliasToValue = new(StringComparer.Ordinal);

    public EnumKeyMap(string serializationKey)
    {
        if (string.IsNullOrWhiteSpace(serializationKey))
        {
            throw new ArgumentException("Enum serializationKey must be non-empty.", nameof(serializationKey));
        }

        SerializationKey = serializationKey;
    }

    public string SerializationKey { get; }

    public Type EnumType => typeof(TEnum);

    public EnumKeyMap<TEnum> Add(TEnum value, string serializationKey, params string[] aliases)
    {
        if (string.IsNullOrWhiteSpace(serializationKey))
        {
            throw new ArgumentException(
                $"Enum '{typeof(TEnum).Name}' member '{value}' must define a non-empty serializationKey.",
                nameof(serializationKey));
        }

        if (_valueToKey.ContainsKey(value))
        {
            throw new ArgumentException(
                $"Enum '{typeof(TEnum).Name}' member '{value}' is already registered.",
                nameof(value));
        }

        if (_keyOrAliasToValue.ContainsKey(serializationKey))
        {
            throw new ArgumentException(
                $"Enum '{typeof(TEnum).Name}' serializationKey '{serializationKey}' collides with an existing key or alias.",
                nameof(serializationKey));
        }

        var validatedAliases = new List<string>(aliases?.Length ?? 0);
        if (aliases is not null)
        {
            var seenInCall = new HashSet<string>(StringComparer.Ordinal) { serializationKey };
            foreach (var alias in aliases)
            {
                if (string.IsNullOrWhiteSpace(alias))
                {
                    throw new ArgumentException(
                        $"Enum '{typeof(TEnum).Name}' member '{value}' contains an empty or whitespace alias.",
                        nameof(aliases));
                }

                if (!seenInCall.Add(alias) || _keyOrAliasToValue.ContainsKey(alias))
                {
                    throw new ArgumentException(
                        $"Enum '{typeof(TEnum).Name}' alias '{alias}' collides with an existing key or alias.",
                        nameof(aliases));
                }

                validatedAliases.Add(alias);
            }
        }

        _valueToKey[value] = serializationKey;
        _keyOrAliasToValue[serializationKey] = value;
        foreach (var alias in validatedAliases)
        {
            _keyOrAliasToValue[alias] = value;
        }

        return this;
    }

    public string GetKey(TEnum value)
    {
        if (_valueToKey.TryGetValue(value, out var key))
        {
            return key;
        }

        throw new FrifloSerializationException(
            FrifloSerializationErrorKind.UnknownEnumValue,
            $"Enum '{typeof(TEnum).Name}' value '{value}' is not registered in EnumKeyMap '{SerializationKey}'.");
    }

    public bool TryParse(string keyOrAlias, out TEnum value)
    {
        if (keyOrAlias is null)
        {
            value = default;
            return false;
        }

        return _keyOrAliasToValue.TryGetValue(keyOrAlias, out value);
    }

    public TEnum Parse(string keyOrAlias, string context)
    {
        if (TryParse(keyOrAlias, out var value))
        {
            return value;
        }

        throw new FrifloSerializationException(
            FrifloSerializationErrorKind.UnknownEnumValue,
            $"Unknown value '{keyOrAlias}' for enum '{typeof(TEnum).Name}' ({SerializationKey}) at {context}.");
    }
}
