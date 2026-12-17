using Friflo.Engine.ECS;

namespace Runtime.Friflo.Serialization;

public sealed class FrifloSerializationRegistry
{
    private readonly Dictionary<Type, IEnumKeyMap> _enumsByType = new();
    private readonly Dictionary<string, IEnumKeyMap> _enumsByKey = new(StringComparer.Ordinal);

    private readonly Dictionary<string, TagDescriptor> _tagsByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, TagDescriptor> _tagsByType = new();

    private readonly Dictionary<string, ComponentEntryDescriptor> _componentsByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<Type, ComponentEntryDescriptor> _componentsByType = new();

    private TagDescriptor[]? _sortedTagsCache;
    private ComponentEntryDescriptor[]? _sortedComponentsCache;

    public FrifloSerializationRegistry RegisterEnum<TEnum>(EnumKeyMap<TEnum> map)
        where TEnum : struct, Enum
    {
        ArgumentNullException.ThrowIfNull(map);

        if (_enumsByType.ContainsKey(typeof(TEnum)))
        {
            throw new ArgumentException($"Enum type '{typeof(TEnum).FullName}' is already registered.", nameof(map));
        }

        if (_enumsByKey.ContainsKey(map.SerializationKey))
        {
            throw new ArgumentException($"Enum serializationKey '{map.SerializationKey}' is already registered.", nameof(map));
        }

        _enumsByType[typeof(TEnum)] = map;
        _enumsByKey[map.SerializationKey] = map;
        return this;
    }

    public FrifloSerializationRegistry RegisterTag<TTag>(string tagSerializationKey)
        where TTag : struct, ITag
    {
        ValidateKey(tagSerializationKey, nameof(tagSerializationKey));

        if (_tagsByKey.ContainsKey(tagSerializationKey))
        {
            throw new ArgumentException($"Tag serializationKey '{tagSerializationKey}' is already registered.", nameof(tagSerializationKey));
        }

        if (_tagsByType.ContainsKey(typeof(TTag)))
        {
            throw new ArgumentException($"Tag type '{typeof(TTag).FullName}' is already registered.");
        }

        var descriptor = new TagDescriptor<TTag>(tagSerializationKey);
        _tagsByKey[tagSerializationKey] = descriptor;
        _tagsByType[typeof(TTag)] = descriptor;
        _sortedTagsCache = null;
        return this;
    }

    public FrifloSerializationRegistry RegisterComponent<TComponent>(
        string componentSerializationKey,
        Action<FrifloFieldWriter, TComponent> write,
        Func<FrifloFieldReader, TComponent> read)
        where TComponent : struct, IComponent
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(read);

        if (typeof(ILinkComponent).IsAssignableFrom(typeof(TComponent)))
        {
            throw new ArgumentException(
                $"Type '{typeof(TComponent).FullName}' implements ILinkComponent and must be registered via RegisterLinkComponent.",
                nameof(TComponent));
        }

        var descriptor = new ComponentDescriptor<TComponent>(componentSerializationKey, write, read);
        RegisterComponentEntry(descriptor);
        return this;
    }

    public FrifloSerializationRegistry RegisterLinkComponent<TLink>(
        string componentSerializationKey,
        Action<FrifloFieldWriter, TLink> write,
        Func<FrifloFieldReader, Func<EntityStore, TLink>> read)
        where TLink : struct, ILinkComponent
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(read);

        var descriptor = new LinkComponentDescriptor<TLink>(componentSerializationKey, write, read);
        RegisterComponentEntry(descriptor);
        return this;
    }

    public FrifloSerializationRegistry RegisterLinkRelation<TRelation>(
        string relationSerializationKey,
        Action<FrifloFieldWriter, TRelation> write,
        Func<FrifloFieldReader, Func<EntityStore, TRelation>> read)
        where TRelation : struct, ILinkRelation
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(read);

        var descriptor = new LinkRelationDescriptor<TRelation>(relationSerializationKey, write, read);
        RegisterComponentEntry(descriptor);
        return this;
    }

    public FrifloSerializationRegistry RegisterValueRelation<TRelation>(
        string relationSerializationKey,
        Action<FrifloFieldWriter, TRelation> write,
        Func<FrifloFieldReader, TRelation> read)
        where TRelation : struct, IRelation
    {
        ArgumentNullException.ThrowIfNull(write);
        ArgumentNullException.ThrowIfNull(read);

        if (typeof(ILinkRelation).IsAssignableFrom(typeof(TRelation)))
        {
            throw new ArgumentException(
                $"Type '{typeof(TRelation).FullName}' implements ILinkRelation and must be registered via RegisterLinkRelation.",
                nameof(TRelation));
        }

        var descriptor = new ValueRelationDescriptor<TRelation>(relationSerializationKey, write, read);
        RegisterComponentEntry(descriptor);
        return this;
    }

    public EnumKeyMap<TEnum> GetEnumMap<TEnum>()
        where TEnum : struct, Enum
    {
        if (_enumsByType.TryGetValue(typeof(TEnum), out var map))
        {
            return (EnumKeyMap<TEnum>)map;
        }

        throw new FrifloSerializationException(
            FrifloSerializationErrorKind.UnregisteredRuntimeType,
            $"Enum type '{typeof(TEnum).FullName}' is not registered in FrifloSerializationRegistry.");
    }

    internal bool TryGetTagByKey(string key, out TagDescriptor descriptor) =>
        _tagsByKey.TryGetValue(key, out descriptor!);

    internal bool TryGetComponentByKey(string key, out ComponentEntryDescriptor descriptor) =>
        _componentsByKey.TryGetValue(key, out descriptor!);

    internal bool IsComponentTypeRegistered(Type clrType) =>
        _componentsByType.ContainsKey(clrType);

    internal IReadOnlyList<TagDescriptor> GetSortedTags()
    {
        if (_sortedTagsCache is null)
        {
            var list = new TagDescriptor[_tagsByKey.Count];
            _tagsByKey.Values.CopyTo(list, 0);
            Array.Sort(list, static (a, b) => string.CompareOrdinal(a.Key, b.Key));
            _sortedTagsCache = list;
        }

        return _sortedTagsCache;
    }

    internal IReadOnlyList<ComponentEntryDescriptor> GetSortedComponents()
    {
        if (_sortedComponentsCache is null)
        {
            var list = new ComponentEntryDescriptor[_componentsByKey.Count];
            _componentsByKey.Values.CopyTo(list, 0);
            Array.Sort(list, static (a, b) => string.CompareOrdinal(a.Key, b.Key));
            _sortedComponentsCache = list;
        }

        return _sortedComponentsCache;
    }

    private void RegisterComponentEntry(ComponentEntryDescriptor descriptor)
    {
        ValidateKey(descriptor.Key, nameof(descriptor.Key));

        if (_componentsByKey.ContainsKey(descriptor.Key))
        {
            throw new ArgumentException(
                $"Component/relation serializationKey '{descriptor.Key}' is already registered.",
                nameof(descriptor));
        }

        if (_componentsByType.ContainsKey(descriptor.ClrType))
        {
            throw new ArgumentException(
                $"Component/relation CLR type '{descriptor.ClrType.FullName}' is already registered.",
                nameof(descriptor));
        }

        _componentsByKey[descriptor.Key] = descriptor;
        _componentsByType[descriptor.ClrType] = descriptor;
        _sortedComponentsCache = null;
    }

    private static void ValidateKey(string key, string paramName)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            throw new ArgumentException("Serialization key must be non-empty.", paramName);
        }
    }
}
