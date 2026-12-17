using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Modeling.Generation.Config;

namespace Modeling.Generation.Output;

public sealed record ManifestWriteReport(
    string ManifestPath,
    IReadOnlyList<string> WrittenFiles,
    IReadOnlyList<string> DeletedOrphans);

/// <summary>
/// Writes generated files deterministically (UTF-8 without BOM, LF-only) and enforces the strict
/// anti-orphan manifest contract: only files listed in the previous manifest, absent from the new
/// manifest, and resolving strictly inside <c>outputDirectory</c> are ever deleted.
/// </summary>
public static class ManifestFileWriter
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions ManifestJsonOptions = CreateManifestOptions();

    public static ManifestWriteReport Write(
        string outputDirectory,
        GenerationTarget target,
        IReadOnlyList<GeneratedFile> files)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        ArgumentNullException.ThrowIfNull(files);

        string fullOutputDir = Path.GetFullPath(outputDirectory);
        Directory.CreateDirectory(fullOutputDir);

        string manifestPath = Path.Combine(fullOutputDir, GenerationManifest.DefaultFileName);

        // 1. Validate ALL new relative paths before touching disk.
        var normalizedNewFiles = new List<(string RelativePath, string FullPath, string Content)>(files.Count);
        var newPathSet = new HashSet<string>(StringComparer.Ordinal);

        foreach (var file in files)
        {
            string normalizedRel = NormalizeAndValidateRelativePath(file.RelativePath, fullOutputDir, out string fullPath);
            if (!newPathSet.Add(normalizedRel))
            {
                throw new InvalidOperationException($"Duplicate generated file path '{normalizedRel}'.");
            }

            string lfContent = NormalizeLf(file.Content);
            normalizedNewFiles.Add((normalizedRel, fullPath, lfContent));
        }

        normalizedNewFiles.Sort(static (a, b) => string.CompareOrdinal(a.RelativePath, b.RelativePath));

        // 2. Load and strictly validate previous manifest (if present).
        var previousEntries = new List<(string RelativePath, string FullPath)>();
        if (File.Exists(manifestPath))
        {
            string prevJson = File.ReadAllText(manifestPath, Utf8NoBom);
            var prevManifest = JsonSerializer.Deserialize<GenerationManifest>(prevJson, ManifestJsonOptions)
                ?? throw new InvalidOperationException($"Existing manifest '{manifestPath}' deserialized to null.");

            if (prevManifest.SchemaVersion != GenerationManifest.CurrentSchemaVersion)
            {
                throw new InvalidOperationException(
                    $"Unsupported manifest schemaVersion '{prevManifest.SchemaVersion}' in '{manifestPath}'.");
            }

            foreach (var prevRel in prevManifest.Files)
            {
                string normalizedPrev = NormalizeAndValidateRelativePath(prevRel, fullOutputDir, out string prevFullPath);
                previousEntries.Add((normalizedPrev, prevFullPath));
            }
        }

        // 3. Write all new files deterministically.
        var writtenRelPaths = new List<string>(normalizedNewFiles.Count);
        foreach (var (relPath, fullPath, content) in normalizedNewFiles)
        {
            string? dir = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }

            File.WriteAllText(fullPath, content, Utf8NoBom);
            writtenRelPaths.Add(relPath);
        }

        // 4. Delete ONLY orphans that were in the previous manifest, are absent from the new manifest,
        //    and resolved strictly inside fullOutputDir.
        var deletedOrphans = new List<string>();
        foreach (var (prevRel, prevFullPath) in previousEntries)
        {
            if (newPathSet.Contains(prevRel))
            {
                continue;
            }

            if (File.Exists(prevFullPath))
            {
                File.Delete(prevFullPath);
                deletedOrphans.Add(prevRel);
            }
        }

        deletedOrphans.Sort(StringComparer.Ordinal);

        // 5. Write updated manifest deterministically.
        var newManifest = new GenerationManifest
        {
            SchemaVersion = GenerationManifest.CurrentSchemaVersion,
            Target = target,
            Files = writtenRelPaths
        };

        string manifestJson = NormalizeLf(JsonSerializer.Serialize(newManifest, ManifestJsonOptions));
        File.WriteAllText(manifestPath, manifestJson, Utf8NoBom);

        return new ManifestWriteReport(manifestPath, writtenRelPaths, deletedOrphans);
    }

    internal static string NormalizeAndValidateRelativePath(
        string relativePath,
        string fullOutputDir,
        out string fullResolvedPath)
    {
        if (string.IsNullOrWhiteSpace(relativePath))
        {
            throw new InvalidOperationException("Manifest path cannot be empty or whitespace.");
        }

        string normalized = relativePath.Replace('\\', '/');

        if (Path.IsPathRooted(normalized) ||
            normalized.StartsWith('/') ||
            (normalized.Length >= 2 && normalized[1] == ':'))
        {
            throw new InvalidOperationException(
                $"Manifest path '{relativePath}' must be relative to the output directory.");
        }

        var segments = normalized.Split('/');
        foreach (var segment in segments)
        {
            if (string.IsNullOrEmpty(segment) || segment == "." || segment == "..")
            {
                throw new InvalidOperationException(
                    $"Manifest path '{relativePath}' contains forbidden segment '{segment}'.");
            }
        }

        if (string.Equals(normalized, GenerationManifest.DefaultFileName, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Generated file path cannot overwrite manifest file '{GenerationManifest.DefaultFileName}'.");
        }

        string combined = Path.Combine(fullOutputDir, Path.Combine(segments));
        fullResolvedPath = Path.GetFullPath(combined);

        string expectedPrefix = fullOutputDir.EndsWith(Path.DirectorySeparatorChar)
            ? fullOutputDir
            : fullOutputDir + Path.DirectorySeparatorChar;

        if (!fullResolvedPath.StartsWith(expectedPrefix, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"Manifest path '{relativePath}' resolves outside output directory '{fullOutputDir}'.");
        }

        return normalized;
    }

    private static string NormalizeLf(string text)
    {
        if (text.Contains('\r'))
        {
            text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }

        return text.EndsWith('\n') ? text : text + "\n";
    }

    private static JsonSerializerOptions CreateManifestOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            PropertyNameCaseInsensitive = false,
            WriteIndented = true,
            IndentSize = 2,
            NewLine = "\n",
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            ReadCommentHandling = JsonCommentHandling.Disallow,
            AllowTrailingCommas = false
        };

        options.Converters.Add(new JsonStringEnumConverter());
        return options;
    }
}
