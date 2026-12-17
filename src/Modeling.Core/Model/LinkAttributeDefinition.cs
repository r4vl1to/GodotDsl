namespace Modeling.Core.Model;

public sealed class LinkAttributeDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string TypeId { get; set; } = string.Empty;

    public string? SourceTargetAttributeId { get; set; }

    public string SerializationKey { get; set; } = string.Empty;
}
