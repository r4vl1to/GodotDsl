using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Modeling.Edit.Layout;

public static class LayoutSerializer
{
    private const string ModelSuffix = ".model.json";
    private const string LayoutSuffix = ".layout.json";

    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static string GetDefaultLayoutPath(string modelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);

        if (modelPath.EndsWith(ModelSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return modelPath[..^ModelSuffix.Length] + LayoutSuffix;
        }

        var directory = Path.GetDirectoryName(modelPath);
        var fileNameWithoutExt = Path.GetFileNameWithoutExtension(modelPath);
        var layoutFileName = fileNameWithoutExt + LayoutSuffix;
        return string.IsNullOrEmpty(directory) ? layoutFileName : Path.Combine(directory, layoutFileName);
    }

    public static string Serialize(DiagramLayout layout)
    {
        ArgumentNullException.ThrowIfNull(layout);

        var canonical = new CanonicalLayoutDocument(
            layout.SchemaVersion,
            new SortedDictionary<string, NodePosition>(layout.Nodes, StringComparer.Ordinal));

        var json = JsonSerializer.Serialize(canonical, Options);
        if (json.Contains('\r'))
        {
            json = json.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }

        return json.EndsWith('\n') ? json : json + "\n";
    }

    public static DiagramLayout Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);

        var layout = JsonSerializer.Deserialize<DiagramLayout>(json, Options);
        if (layout is null)
        {
            throw new JsonException("Layout JSON deserialized to null.");
        }

        if (layout.SchemaVersion != DiagramLayout.CurrentSchemaVersion)
        {
            throw new InvalidDataException(
                $"Unsupported layout schemaVersion '{layout.SchemaVersion}'. Expected {DiagramLayout.CurrentSchemaVersion}.");
        }

        layout.Nodes ??= new Dictionary<string, NodePosition>(StringComparer.Ordinal);
        return layout;
    }

    public static DiagramLayout LoadFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = File.ReadAllText(path, Utf8NoBom);
        return Deserialize(json);
    }

    public static void SaveToFile(DiagramLayout layout, string path)
    {
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, Serialize(layout), Utf8NoBom);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        return new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            WriteIndented = true,
            IndentSize = 2,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false
        };
    }

    private sealed record CanonicalLayoutDocument(
        int SchemaVersion,
        SortedDictionary<string, NodePosition> Nodes);
}
