namespace Modeling.Generation.Config;

public enum GenerationTarget
{
    FrifloEcs,
    MinimalOop
}

public sealed class GenModelDocument
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string? ModelPath { get; set; }

    public GenerationTarget Target { get; set; } = GenerationTarget.FrifloEcs;

    public string RootNamespace { get; set; } = string.Empty;

    public string OutputDirectory { get; set; } = "Generated";

    public string? FactoryName { get; set; }

    public bool EmitDebugDeleteGuard { get; set; } = true;

    /// <summary>
    /// Optional hints mapping a Reference or ValueRelation ID to its expected maximum entries per entity.
    /// Used by profile validators (Step 5) to warn on O(N) Friflo relations above ~100 entries.
    /// </summary>
    public Dictionary<string, int>? ExpectedMaxRelations { get; set; }
}
