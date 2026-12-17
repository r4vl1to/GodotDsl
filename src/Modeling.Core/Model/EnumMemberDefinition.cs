namespace Modeling.Core.Model;

public sealed class EnumMemberDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public int Value { get; set; }

    public string SerializationKey { get; set; } = string.Empty;

    public List<string> Aliases { get; set; } = [];
}
