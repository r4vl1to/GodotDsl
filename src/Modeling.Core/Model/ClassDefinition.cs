namespace Modeling.Core.Model;

public sealed class ClassDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string? BaseClassId { get; set; }

    public bool IsAbstract { get; set; }

    public bool IsMarker { get; set; }

    public List<string>? ApplicableToClassIds { get; set; }

    public string? TagSerializationKey { get; set; }

    public List<ComponentGroupDefinition> ComponentGroups { get; set; } = [];

    public List<AttributeDefinition> Attributes { get; set; } = [];

    public List<ReferenceDefinition> References { get; set; } = [];

    public List<ValueRelationDefinition> ValueRelations { get; set; } = [];
}
