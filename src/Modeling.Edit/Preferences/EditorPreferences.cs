using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Modeling.Edit.Preferences;

public sealed class EditorPreferences
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    public string? LastOpenedDirectory { get; set; }

    public bool ConfirmBeforeDelete { get; set; } = true;

    public Dictionary<string, string?>? Shortcuts { get; set; }

    public Dictionary<string, string>? LastGenModelByModelPath { get; set; }
}

public static class EditorPreferencesStore
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        IndentSize = 2,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static EditorPreferences LoadOrDefault(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return new EditorPreferences();
        }

        try
        {
            string json = File.ReadAllText(path, Utf8NoBom);
            var prefs = JsonSerializer.Deserialize<EditorPreferences>(json, Options);
            return prefs ?? new EditorPreferences();
        }
        catch
        {
            return new EditorPreferences();
        }
    }

    public static void Save(string path, EditorPreferences preferences)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(preferences);

        string? directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(preferences, Options);
        if (json.Contains('\r'))
        {
            json = json.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }

        if (!json.EndsWith('\n'))
        {
            json += "\n";
        }

        File.WriteAllText(path, json, Utf8NoBom);
    }

    public static string ResolveInitialDirectory(
        string? lastOpenedDirectory,
        string fallbackSamplesDir,
        string fallbackRootDir)
    {
        if (!string.IsNullOrWhiteSpace(lastOpenedDirectory) && Directory.Exists(lastOpenedDirectory))
        {
            return lastOpenedDirectory;
        }

        if (!string.IsNullOrWhiteSpace(fallbackSamplesDir) && Directory.Exists(fallbackSamplesDir))
        {
            return fallbackSamplesDir;
        }

        return fallbackRootDir;
    }
}
