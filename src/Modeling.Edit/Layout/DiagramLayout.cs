namespace Modeling.Edit.Layout;

public sealed record NodePosition(float X, float Y);

public sealed class DiagramLayout
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public Dictionary<string, NodePosition> Nodes { get; set; } = new(StringComparer.Ordinal);
}
