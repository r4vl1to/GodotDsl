namespace Modeling.Core.Model;

public sealed class ModelPackage
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public List<DataTypeDefinition> DataTypes { get; set; } = [];

    public List<EnumDefinition> Enums { get; set; } = [];

    public List<ClassDefinition> Classes { get; set; } = [];
}
