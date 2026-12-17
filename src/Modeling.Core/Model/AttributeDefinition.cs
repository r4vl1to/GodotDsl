namespace Modeling.Core.Model;

public sealed class AttributeDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string TypeId { get; set; } = string.Empty;

    public bool IsNullable { get; set; }

    public bool IsCollection { get; set; }

    public ModelValue? DefaultValue { get; set; }

    public string? ComponentGroupId { get; set; }

    public string SerializationKey { get; set; } = string.Empty;
}
