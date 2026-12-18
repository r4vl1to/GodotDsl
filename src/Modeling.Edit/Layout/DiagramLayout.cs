namespace Modeling.Edit.Layout;

public sealed record NodePosition(float X, float Y);

public sealed record NodeSize(float Width, float Height);

public readonly record struct NodeRect(float X, float Y, float Width, float Height)
{
    public float Right => X + Width;

    public float Bottom => Y + Height;

    public bool Intersects(NodeRect other, float margin = 0f)
    {
        return X < other.Right + margin &&
               Right + margin > other.X &&
               Y < other.Bottom + margin &&
               Bottom + margin > other.Y;
    }
}

public sealed class DiagramLayout
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public Dictionary<string, NodePosition> Nodes { get; set; } = new(StringComparer.Ordinal);
}
