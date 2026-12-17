using System.Text.Json;
using Friflo.Engine.ECS;

namespace Runtime.Friflo.Serialization;

internal enum ComponentEntryKind
{
    Component,
    LinkComponent,
    LinkRelation,
    ValueRelation
}

internal abstract class TagDescriptor
{
    protected TagDescriptor(string key, Type tagType)
    {
        Key = key;
        TagType = tagType;
    }

    public string Key { get; }

    public Type TagType { get; }

    public abstract bool HasTag(Entity entity);

    public abstract void AddTag(Entity entity);
}

internal sealed class TagDescriptor<TTag> : TagDescriptor
    where TTag : struct, ITag
{
    public TagDescriptor(string key)
        : base(key, typeof(TTag))
    {
    }

    public override bool HasTag(Entity entity) => entity.Tags.Has<TTag>();

    public override void AddTag(Entity entity) => entity.AddTag<TTag>();
}

internal abstract class ComponentEntryDescriptor
{
    protected ComponentEntryDescriptor(string key, Type clrType, ComponentEntryKind kind)
    {
        Key = key;
        ClrType = clrType;
        Kind = kind;
    }

    public string Key { get; }

    public Type ClrType { get; }

    public ComponentEntryKind Kind { get; }

    public abstract bool HasEntry(Entity entity);

    public abstract bool TryWrite(Entity entity, Utf8JsonWriter writer, FrifloSerializationRegistry registry);

    public abstract Action<Entity, EntityStore> StageRead(
        JsonElement jsonValue,
        FrifloSerializationRegistry registry,
        IReadOnlySet<int> validEntityIds,
        string context);
}

internal sealed class ComponentDescriptor<TComponent> : ComponentEntryDescriptor
    where TComponent : struct, IComponent
{
    private readonly Action<FrifloFieldWriter, TComponent> _write;
    private readonly Func<FrifloFieldReader, TComponent> _read;

    public ComponentDescriptor(
        string key,
        Action<FrifloFieldWriter, TComponent> write,
        Func<FrifloFieldReader, TComponent> read)
        : base(key, typeof(TComponent), ComponentEntryKind.Component)
    {
        _write = write;
        _read = read;
    }

    public override bool HasEntry(Entity entity) => entity.TryGetComponent<TComponent>(out _);

    public override bool TryWrite(Entity entity, Utf8JsonWriter writer, FrifloSerializationRegistry registry)
    {
        if (!entity.TryGetComponent<TComponent>(out var component))
        {
            return false;
        }

        writer.WritePropertyName(Key);
        writer.WriteStartObject();
        var fieldWriter = new FrifloFieldWriter(writer, registry, $"entity[{entity.Id}].components['{Key}']");
        _write(fieldWriter, component);
        writer.WriteEndObject();
        return true;
    }

    public override Action<Entity, EntityStore> StageRead(
        JsonElement jsonValue,
        FrifloSerializationRegistry registry,
        IReadOnlySet<int> validEntityIds,
        string context)
    {
        var reader = new FrifloFieldReader(jsonValue, registry, validEntityIds, context);
        var value = _read(reader);
        reader.EnsureNoUnknownFields();
        return (entity, _) => entity.AddComponent(value);
    }
}

internal sealed class LinkComponentDescriptor<TLink> : ComponentEntryDescriptor
    where TLink : struct, ILinkComponent
{
    private readonly Action<FrifloFieldWriter, TLink> _write;
    private readonly Func<FrifloFieldReader, Func<EntityStore, TLink>> _read;

    public LinkComponentDescriptor(
        string key,
        Action<FrifloFieldWriter, TLink> write,
        Func<FrifloFieldReader, Func<EntityStore, TLink>> read)
        : base(key, typeof(TLink), ComponentEntryKind.LinkComponent)
    {
        _write = write;
        _read = read;
    }

    public override bool HasEntry(Entity entity) => entity.TryGetComponent<TLink>(out _);

    public override bool TryWrite(Entity entity, Utf8JsonWriter writer, FrifloSerializationRegistry registry)
    {
        if (!entity.TryGetComponent<TLink>(out var link))
        {
            return false;
        }

        writer.WritePropertyName(Key);
        writer.WriteStartObject();
        var fieldWriter = new FrifloFieldWriter(writer, registry, $"entity[{entity.Id}].components['{Key}']");
        _write(fieldWriter, link);
        writer.WriteEndObject();
        return true;
    }

    public override Action<Entity, EntityStore> StageRead(
        JsonElement jsonValue,
        FrifloSerializationRegistry registry,
        IReadOnlySet<int> validEntityIds,
        string context)
    {
        var reader = new FrifloFieldReader(jsonValue, registry, validEntityIds, context);
        var factory = _read(reader);
        reader.EnsureNoUnknownFields();
        return (entity, store) => entity.AddComponent(factory(store));
    }
}

internal sealed class LinkRelationDescriptor<TRelation> : ComponentEntryDescriptor
    where TRelation : struct, ILinkRelation
{
    private readonly Action<FrifloFieldWriter, TRelation> _write;
    private readonly Func<FrifloFieldReader, Func<EntityStore, TRelation>> _read;

    public LinkRelationDescriptor(
        string key,
        Action<FrifloFieldWriter, TRelation> write,
        Func<FrifloFieldReader, Func<EntityStore, TRelation>> read)
        : base(key, typeof(TRelation), ComponentEntryKind.LinkRelation)
    {
        _write = write;
        _read = read;
    }

    public override bool HasEntry(Entity entity) => entity.GetRelations<TRelation>().Length > 0;

    public override bool TryWrite(Entity entity, Utf8JsonWriter writer, FrifloSerializationRegistry registry)
    {
        var relations = entity.GetRelations<TRelation>();
        if (relations.Length == 0)
        {
            return false;
        }

        writer.WritePropertyName(Key);
        writer.WriteStartArray();
        for (int i = 0; i < relations.Length; i++)
        {
            writer.WriteStartObject();
            var fieldWriter = new FrifloFieldWriter(writer, registry, $"entity[{entity.Id}].components['{Key}'][{i}]");
            _write(fieldWriter, relations[i]);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        return true;
    }

    public override Action<Entity, EntityStore> StageRead(
        JsonElement jsonValue,
        FrifloSerializationRegistry registry,
        IReadOnlySet<int> validEntityIds,
        string context)
    {
        if (jsonValue.ValueKind != JsonValueKind.Array)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidFieldType,
                $"Expected a JSON array for relation '{Key}' at {context}, found {jsonValue.ValueKind}.");
        }

        var factories = new List<Func<EntityStore, TRelation>>();
        int index = 0;
        foreach (var item in jsonValue.EnumerateArray())
        {
            var reader = new FrifloFieldReader(item, registry, validEntityIds, $"{context}[{index}]");
            var factory = _read(reader);
            reader.EnsureNoUnknownFields();
            factories.Add(factory);
            index++;
        }

        return (entity, store) =>
        {
            foreach (var factory in factories)
            {
                var rel = factory(store);
                entity.AddRelation(rel);
            }
        };
    }
}

internal sealed class ValueRelationDescriptor<TRelation> : ComponentEntryDescriptor
    where TRelation : struct, IRelation
{
    private readonly Action<FrifloFieldWriter, TRelation> _write;
    private readonly Func<FrifloFieldReader, TRelation> _read;

    public ValueRelationDescriptor(
        string key,
        Action<FrifloFieldWriter, TRelation> write,
        Func<FrifloFieldReader, TRelation> read)
        : base(key, typeof(TRelation), ComponentEntryKind.ValueRelation)
    {
        _write = write;
        _read = read;
    }

    public override bool HasEntry(Entity entity) => entity.GetRelations<TRelation>().Length > 0;

    public override bool TryWrite(Entity entity, Utf8JsonWriter writer, FrifloSerializationRegistry registry)
    {
        var relations = entity.GetRelations<TRelation>();
        if (relations.Length == 0)
        {
            return false;
        }

        writer.WritePropertyName(Key);
        writer.WriteStartArray();
        for (int i = 0; i < relations.Length; i++)
        {
            writer.WriteStartObject();
            var fieldWriter = new FrifloFieldWriter(writer, registry, $"entity[{entity.Id}].components['{Key}'][{i}]");
            _write(fieldWriter, relations[i]);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
        return true;
    }

    public override Action<Entity, EntityStore> StageRead(
        JsonElement jsonValue,
        FrifloSerializationRegistry registry,
        IReadOnlySet<int> validEntityIds,
        string context)
    {
        if (jsonValue.ValueKind != JsonValueKind.Array)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidFieldType,
                $"Expected a JSON array for value relation '{Key}' at {context}, found {jsonValue.ValueKind}.");
        }

        var values = new List<TRelation>();
        int index = 0;
        foreach (var item in jsonValue.EnumerateArray())
        {
            var reader = new FrifloFieldReader(item, registry, validEntityIds, $"{context}[{index}]");
            var value = _read(reader);
            reader.EnsureNoUnknownFields();
            values.Add(value);
            index++;
        }

        return (entity, _) =>
        {
            foreach (var value in values)
            {
                entity.AddRelation(value);
            }
        };
    }
}
