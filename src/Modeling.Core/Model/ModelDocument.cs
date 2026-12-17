namespace Modeling.Core.Model;

public sealed class ModelDocument
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public ModelPackage Package { get; set; } = new();
}
