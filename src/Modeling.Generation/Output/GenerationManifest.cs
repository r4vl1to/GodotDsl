using Modeling.Generation.Config;

namespace Modeling.Generation.Output;

public sealed class GenerationManifest
{
    public const int CurrentSchemaVersion = 1;
    public const string DefaultFileName = ".generated-manifest.json";

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public GenerationTarget Target { get; set; }

    public List<string> Files { get; set; } = [];
}
