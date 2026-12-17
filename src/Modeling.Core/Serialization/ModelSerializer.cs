using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Modeling.Core.Model;

namespace Modeling.Core.Serialization;

public static class ModelSerializer
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions Options = CreateOptions();

    public static string Serialize(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var json = JsonSerializer.Serialize(document, Options);
        // Ensure deterministic LF-only line endings across all platforms (Windows/Linux/macOS).
        if (json.Contains('\r'))
        {
            json = json.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }

        return json.EndsWith('\n') ? json : json + "\n";
    }

    public static ModelDocument Deserialize(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        var document = JsonSerializer.Deserialize<ModelDocument>(json, Options);
        if (document is null)
        {
            throw new JsonException("Model JSON deserialized to null.");
        }

        return document;
    }

    public static ModelDocument LoadFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = File.ReadAllText(path, Utf8NoBom);
        return Deserialize(json);
    }

    public static void SaveToFile(ModelDocument document, string path)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var json = Serialize(document);
        File.WriteAllText(path, json, Utf8NoBom);
    }

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(ConfigureConditionalSerialization);

        var options = new JsonSerializerOptions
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
            AllowTrailingCommas = false,
            TypeInfoResolver = resolver
        };

        options.Converters.Add(new JsonStringEnumConverter());
        options.Converters.Add(new ModelValueJsonConverter());
        return options;
    }

    private static void ConfigureConditionalSerialization(JsonTypeInfo typeInfo)
    {
        if (typeInfo.Type == typeof(AttributeDefinition))
        {
            foreach (var prop in typeInfo.Properties)
            {
                if (string.Equals(prop.Name, "isCollection", StringComparison.Ordinal))
                {
                    prop.ShouldSerialize = static (_, value) => value is true;
                }
            }
        }
        else if (typeInfo.Type == typeof(ReferenceDefinition))
        {
            foreach (var prop in typeInfo.Properties)
            {
                if (string.Equals(prop.Name, "isDerivedOpposite", StringComparison.Ordinal))
                {
                    prop.ShouldSerialize = static (obj, value) =>
                        value is true || ((ReferenceDefinition)obj).OppositeReferenceId is not null;
                }
            }
        }
    }
}
