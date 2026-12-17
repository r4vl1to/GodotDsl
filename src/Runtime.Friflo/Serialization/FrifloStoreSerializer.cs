using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Friflo.Engine.ECS;

namespace Runtime.Friflo.Serialization;

public sealed class FrifloStoreSerializer
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonDocumentOptions DocumentOptions = new()
    {
        AllowTrailingCommas = false,
        CommentHandling = JsonCommentHandling.Disallow
    };

    private readonly FrifloSerializationRegistry _registry;

    public FrifloStoreSerializer(FrifloSerializationRegistry registry)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
    }

    public string WriteToString(EntityStore store, bool writeIndented = true)
    {
        ArgumentNullException.ThrowIfNull(store);
        using var ms = new MemoryStream();
        WriteToStream(store, ms, writeIndented);
        var json = Utf8NoBom.GetString(ms.ToArray());
        return json.EndsWith('\n') ? json : json + "\n";
    }

    public void WriteToStream(EntityStore store, Stream stream, bool writeIndented = true)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(stream);

        var entities = new List<Entity>(store.Count);
        foreach (var entity in store.Entities)
        {
            entities.Add(entity);
        }
        entities.Sort(static (a, b) => a.Id.CompareTo(b.Id));

        var sortedComponents = _registry.GetSortedComponents();
        var sortedTags = _registry.GetSortedTags();

        var writerOptions = new JsonWriterOptions
        {
            Indented = writeIndented,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        using var writer = new Utf8JsonWriter(stream, writerOptions);
        writer.WriteStartArray();

        foreach (var entity in entities)
        {
            WriteEntity(entity, writer, sortedComponents, sortedTags);
        }

        writer.WriteEndArray();
        writer.Flush();
    }

    public void ReadIntoStore(EntityStore targetStore, string json)
    {
        ArgumentNullException.ThrowIfNull(targetStore);
        ArgumentNullException.ThrowIfNull(json);

        EnsureTargetStoreIsEmpty(targetStore);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidJson,
                $"Invalid JSON save payload: {ex.Message}",
                ex);
        }

        using (document)
        {
            ReadDocumentIntoEmptyStore(targetStore, document.RootElement);
        }
    }

    public void ReadIntoStore(EntityStore targetStore, Stream stream)
    {
        ArgumentNullException.ThrowIfNull(targetStore);
        ArgumentNullException.ThrowIfNull(stream);

        EnsureTargetStoreIsEmpty(targetStore);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(stream, DocumentOptions);
        }
        catch (JsonException ex)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidJson,
                $"Invalid JSON save payload: {ex.Message}",
                ex);
        }

        using (document)
        {
            ReadDocumentIntoEmptyStore(targetStore, document.RootElement);
        }
    }

    public bool TryReadIntoStore(EntityStore targetStore, string json, out FrifloSerializationException? error)
    {
        try
        {
            ReadIntoStore(targetStore, json);
            error = null;
            return true;
        }
        catch (FrifloSerializationException ex)
        {
            error = ex;
            return false;
        }
    }

    public bool TryReadIntoStore(EntityStore targetStore, Stream stream, out FrifloSerializationException? error)
    {
        try
        {
            ReadIntoStore(targetStore, stream);
            error = null;
            return true;
        }
        catch (FrifloSerializationException ex)
        {
            error = ex;
            return false;
        }
    }

    private void WriteEntity(
        Entity entity,
        Utf8JsonWriter writer,
        IReadOnlyList<ComponentEntryDescriptor> sortedComponents,
        IReadOnlyList<TagDescriptor> sortedTags)
    {
        // Verify every runtime component attached to the entity (except Friflo's TreeNode) is registered.
        foreach (var comp in entity.Components)
        {
            var clrType = comp.Type.Type;
            if (clrType == typeof(TreeNode))
            {
                continue;
            }

            if (!_registry.IsComponentTypeRegistered(clrType))
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.UnregisteredRuntimeType,
                    $"Entity {entity.Id} contains unregistered component type '{clrType.FullName}'.");
            }
        }

        // Collect matched tags and verify none are unregistered.
        var presentTags = new List<string>();
        foreach (var tag in sortedTags)
        {
            if (tag.HasTag(entity))
            {
                presentTags.Add(tag.Key);
            }
        }

        if (presentTags.Count != entity.Tags.Count)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.UnregisteredRuntimeType,
                $"Entity {entity.Id} contains {entity.Tags.Count - presentTags.Count} unregistered tag(s).");
        }

        writer.WriteStartObject();
        writer.WriteNumber("id", entity.Id);

        if (entity.ChildEntities.Count > 0)
        {
            writer.WritePropertyName("children");
            writer.WriteStartArray();
            foreach (var child in entity.ChildEntities)
            {
                writer.WriteNumberValue(child.Id);
            }
            writer.WriteEndArray();
        }

        bool startedComponents = false;
        foreach (var descriptor in sortedComponents)
        {
            if (!descriptor.HasEntry(entity))
            {
                continue;
            }

            if (!startedComponents)
            {
                writer.WritePropertyName("components");
                writer.WriteStartObject();
                startedComponents = true;
            }

            descriptor.TryWrite(entity, writer, _registry);
        }

        if (startedComponents)
        {
            writer.WriteEndObject();
        }

        if (presentTags.Count > 0)
        {
            writer.WritePropertyName("tags");
            writer.WriteStartArray();
            foreach (var tagKey in presentTags)
            {
                writer.WriteStringValue(tagKey);
            }
            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private void ReadDocumentIntoEmptyStore(EntityStore targetStore, JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Array)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidJson,
                $"Expected root JSON array of entities, found {root.ValueKind}.");
        }

        // Stage 1A: collect and validate all entity shells & IDs (no store mutations yet).
        var rawEntities = new List<RawEntityShell>();
        var validEntityIds = new HashSet<int>();

        int elementIndex = 0;
        foreach (var element in root.EnumerateArray())
        {
            var shell = ParseRawEntityShell(element, elementIndex);
            if (!validEntityIds.Add(shell.Id))
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.DuplicateEntityId,
                    $"Duplicate entity id '{shell.Id}' at root[{elementIndex}].");
            }

            rawEntities.Add(shell);
            elementIndex++;
        }

        // Stage 1B: validate hierarchy, tags, components, links, relations, and enums completely before touching targetStore.
        var stagedEntities = new List<StagedEntity>(rawEntities.Count);
        var parentByChild = new Dictionary<int, int>();

        foreach (var raw in rawEntities)
        {
            var staged = StageEntity(raw, validEntityIds, parentByChild);
            stagedEntities.Add(staged);
        }

        ValidateHierarchyAcyclic(parentByChild);

        // Stage 2: apply to targetStore in two passes (guaranteed empty beforehand; roll back on unexpected failure).
        try
        {
            // Pass 1: create entities with preserved IDs, add tags and non-link IComponents.
            foreach (var staged in stagedEntities)
            {
                var entity = targetStore.CreateEntity(staged.Id);

                foreach (var tag in staged.Tags)
                {
                    tag.AddTag(entity);
                }

                foreach (var applyComponent in staged.Pass1Components)
                {
                    applyComponent(entity, targetStore);
                }
            }

            // Pass 2: resolve children, ILinkComponent, ILinkRelation, and IRelation<TKey> (supports forward references & multi-relation).
            foreach (var staged in stagedEntities)
            {
                var entity = targetStore.GetEntityById(staged.Id);

                foreach (var childId in staged.Children)
                {
                    var child = targetStore.GetEntityById(childId);
                    entity.AddChild(child);
                }

                foreach (var applyPass2 in staged.Pass2LinksAndRelations)
                {
                    applyPass2(entity, targetStore);
                }
            }
        }
        catch
        {
            RollbackStore(targetStore);
            throw;
        }
    }

    private static RawEntityShell ParseRawEntityShell(JsonElement element, int index)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidJson,
                $"Expected entity JSON object at root[{index}], found {element.ValueKind}.");
        }

        int? id = null;
        JsonElement? children = null;
        JsonElement? components = null;
        JsonElement? tags = null;
        var seenProps = new HashSet<string>(StringComparer.Ordinal);

        foreach (var prop in element.EnumerateObject())
        {
            if (!seenProps.Add(prop.Name))
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.InvalidJson,
                    $"Duplicate property '{prop.Name}' on entity at root[{index}].");
            }

            switch (prop.Name)
            {
                case "id":
                    if (prop.Value.ValueKind != JsonValueKind.Number || !prop.Value.TryGetInt32(out int parsedId) || parsedId <= 0)
                    {
                        throw new FrifloSerializationException(
                            FrifloSerializationErrorKind.InvalidEntityId,
                            $"Entity at root[{index}] must have a positive int32 'id'.");
                    }
                    id = parsedId;
                    break;

                case "children":
                    children = prop.Value;
                    break;

                case "components":
                    components = prop.Value;
                    break;

                case "tags":
                    tags = prop.Value;
                    break;

                default:
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.UnknownEntityProperty,
                        $"Unknown property '{prop.Name}' on entity at root[{index}].");
            }
        }

        if (id is null)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.InvalidEntityId,
                $"Entity at root[{index}] is missing required 'id' property.");
        }

        return new RawEntityShell(id.Value, children, components, tags);
    }

    private StagedEntity StageEntity(
        RawEntityShell raw,
        HashSet<int> validEntityIds,
        Dictionary<int, int> parentByChild)
    {
        var staged = new StagedEntity(raw.Id);

        // Children
        if (raw.Children is { } childrenEl)
        {
            if (childrenEl.ValueKind != JsonValueKind.Array)
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.InvalidFieldType,
                    $"Expected JSON array for 'children' on entity {raw.Id}, found {childrenEl.ValueKind}.");
            }

            int idx = 0;
            foreach (var childEl in childrenEl.EnumerateArray())
            {
                if (childEl.ValueKind != JsonValueKind.Number || !childEl.TryGetInt32(out int childId) || childId <= 0)
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.InvalidFieldType,
                        $"Invalid child entity id at entity[{raw.Id}].children[{idx}].");
                }

                if (!validEntityIds.Contains(childId))
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.MissingTargetEntity,
                        $"Child entity id '{childId}' referenced by entity {raw.Id} does not exist in the save document.");
                }

                if (childId == raw.Id)
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.InvalidHierarchy,
                        $"Entity {raw.Id} cannot list itself as a child.");
                }

                if (!parentByChild.TryAdd(childId, raw.Id))
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.InvalidHierarchy,
                        $"Child entity {childId} is listed more than once (parents {parentByChild[childId]} and {raw.Id}).");
                }

                staged.Children.Add(childId);
                idx++;
            }
        }

        // Tags
        if (raw.Tags is { } tagsEl)
        {
            if (tagsEl.ValueKind != JsonValueKind.Array)
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.InvalidFieldType,
                    $"Expected JSON array for 'tags' on entity {raw.Id}, found {tagsEl.ValueKind}.");
            }

            var seenTags = new HashSet<string>(StringComparer.Ordinal);
            int idx = 0;
            foreach (var tagEl in tagsEl.EnumerateArray())
            {
                if (tagEl.ValueKind != JsonValueKind.String)
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.InvalidFieldType,
                        $"Expected tag key string at entity[{raw.Id}].tags[{idx}], found {tagEl.ValueKind}.");
                }

                string tagKey = tagEl.GetString()!;
                if (!_registry.TryGetTagByKey(tagKey, out var tagDescriptor))
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.UnknownTagKey,
                        $"Unknown tag key '{tagKey}' on entity {raw.Id}.");
                }

                if (!seenTags.Add(tagKey))
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.InvalidJson,
                        $"Duplicate tag key '{tagKey}' on entity {raw.Id}.");
                }

                staged.Tags.Add(tagDescriptor);
                idx++;
            }
        }

        // Components and relations
        if (raw.Components is { } componentsEl)
        {
            if (componentsEl.ValueKind != JsonValueKind.Object)
            {
                throw new FrifloSerializationException(
                    FrifloSerializationErrorKind.InvalidFieldType,
                    $"Expected JSON object for 'components' on entity {raw.Id}, found {componentsEl.ValueKind}.");
            }

            var seenComponentKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var compProp in componentsEl.EnumerateObject())
            {
                if (!seenComponentKeys.Add(compProp.Name))
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.InvalidJson,
                        $"Duplicate component key '{compProp.Name}' on entity {raw.Id}.");
                }

                if (!_registry.TryGetComponentByKey(compProp.Name, out var descriptor))
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.UnknownComponentKey,
                        $"Unknown component or relation key '{compProp.Name}' on entity {raw.Id}.");
                }

                string context = $"entity[{raw.Id}].components['{compProp.Name}']";
                var applyAction = descriptor.StageRead(compProp.Value, _registry, validEntityIds, context);

                if (descriptor.Kind == ComponentEntryKind.Component)
                {
                    staged.Pass1Components.Add(applyAction);
                }
                else
                {
                    staged.Pass2LinksAndRelations.Add(applyAction);
                }
            }
        }

        return staged;
    }

    private static void ValidateHierarchyAcyclic(Dictionary<int, int> parentByChild)
    {
        foreach (var childId in parentByChild.Keys)
        {
            var visited = new HashSet<int> { childId };
            int current = childId;
            while (parentByChild.TryGetValue(current, out int parentId))
            {
                if (!visited.Add(parentId))
                {
                    throw new FrifloSerializationException(
                        FrifloSerializationErrorKind.InvalidHierarchy,
                        $"Hierarchy cycle detected involving entity {parentId}.");
                }

                current = parentId;
            }
        }
    }

    private static void EnsureTargetStoreIsEmpty(EntityStore targetStore)
    {
        if (targetStore.Count > 0)
        {
            throw new FrifloSerializationException(
                FrifloSerializationErrorKind.NonEmptyStore,
                $"Target EntityStore must be empty before loading a save (current entity count: {targetStore.Count}).");
        }
    }

    private static void RollbackStore(EntityStore store)
    {
        var toDelete = new List<Entity>(store.Count);
        foreach (var entity in store.Entities)
        {
            toDelete.Add(entity);
        }

        foreach (var entity in toDelete)
        {
            if (!entity.IsNull)
            {
                entity.DeleteEntity();
            }
        }
    }

    private readonly record struct RawEntityShell(
        int Id,
        JsonElement? Children,
        JsonElement? Components,
        JsonElement? Tags);

    private sealed class StagedEntity
    {
        public StagedEntity(int id) => Id = id;

        public int Id { get; }

        public List<int> Children { get; } = [];

        public List<TagDescriptor> Tags { get; } = [];

        public List<Action<Entity, EntityStore>> Pass1Components { get; } = [];

        public List<Action<Entity, EntityStore>> Pass2LinksAndRelations { get; } = [];
    }
}
