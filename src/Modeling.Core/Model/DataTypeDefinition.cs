namespace Modeling.Core.Model;

public sealed class DataTypeDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public PrimitiveKind PrimitiveKind { get; set; }
}
