namespace Modeling.Core.Model;

public sealed class EnumDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string SerializationKey { get; set; } = string.Empty;

    public List<EnumMemberDefinition> Members { get; set; } = [];
}
