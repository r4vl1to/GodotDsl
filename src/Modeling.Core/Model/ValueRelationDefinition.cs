namespace Modeling.Core.Model;

public sealed class ValueRelationDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string SerializationKey { get; set; } = string.Empty;

    public string KeyAttributeId { get; set; } = string.Empty;

    public List<AttributeDefinition> Attributes { get; set; } = [];
}
