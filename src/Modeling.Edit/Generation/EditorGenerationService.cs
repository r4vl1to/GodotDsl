using System.Text;
using Modeling.Core.Model;
using Modeling.Core.Validation;
using Modeling.Edit.Editing;
using Modeling.Edit.Validation;
using Modeling.Generation;
using Modeling.Generation.Config;
using Modeling.Generation.Output;

namespace Modeling.Edit.Generation;

public sealed record GenerationConfigEntry(
    string GenModelPath,
    GenModelDocument GenModel,
    string ResolvedOutputDirectory,
    string DisplayLabel);

public sealed record EditorValidationReport(
    IReadOnlyList<DiagnosticNavigationTarget> Items,
    int ErrorCount,
    int WarningCount)
{
    public bool HasErrors => ErrorCount > 0;
}

public sealed record EditorGenerationReport(
    bool Succeeded,
    string OutputDirectory,
    GenerationTarget Target,
    int CreatedCount,
    int ModifiedCount,
    int UnchangedCount,
    int DeletedCount,
    IReadOnlyList<string> WrittenFiles,
    IReadOnlyList<string> DeletedFiles,
    EditorValidationReport Validation);

public sealed class EditorGenerationService
{
    private const string ModelSuffix = ".model.json";
    private const string GenModelSuffix = ".genmodel.json";
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private readonly ModelValidator _coreValidator = new();
    private readonly ModelGenerationPipeline _pipeline = new();

    public static string GetDefaultGenModelPath(string modelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        string full = Path.GetFullPath(modelPath);

        if (full.EndsWith(ModelSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return full[..^ModelSuffix.Length] + GenModelSuffix;
        }

        string dir = Path.GetDirectoryName(full) ?? string.Empty;
        string stem = Path.GetFileNameWithoutExtension(full);
        return Path.Combine(dir, stem + GenModelSuffix);
    }

    public static string GetDefaultOutputDirectory(string modelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        string dir = Path.GetDirectoryName(Path.GetFullPath(modelPath)) ?? Directory.GetCurrentDirectory();
        return Path.Combine(dir, "Generated");
    }

    public static string FormatTargetFriendlyName(GenerationTarget target) => target switch
    {
        GenerationTarget.MinimalOop => "Clases normales de C#",
        GenerationTarget.FrifloEcs => "Alto rendimiento (componentes)",
        _ => target.ToString()
    };

    public static string FormatTargetDescription(GenerationTarget target) => target switch
    {
        GenerationTarget.MinimalOop =>
            "Clases normales de C#: código clásico, fácil de leer y usar en cualquier proyecto C#.",
        GenerationTarget.FrifloEcs =>
            "Alto rendimiento (componentes): pensado para manejar muchos objetos a la vez con el motor incluido en esta plantilla.",
        _ => target.ToString()
    };

    public static string ResolveOutputDirectory(GenModelDocument genModel, string genModelPath)
    {
        ArgumentNullException.ThrowIfNull(genModel);
        ArgumentException.ThrowIfNullOrWhiteSpace(genModelPath);

        string baseDir = Path.GetDirectoryName(Path.GetFullPath(genModelPath)) ?? Directory.GetCurrentDirectory();
        return Path.IsPathRooted(genModel.OutputDirectory)
            ? Path.GetFullPath(genModel.OutputDirectory)
            : Path.GetFullPath(Path.Combine(baseDir, genModel.OutputDirectory));
    }

    public GenerationConfigEntry LoadGenModelEntry(string genModelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(genModelPath);
        string fullPath = Path.GetFullPath(genModelPath);
        var genModel = GenModelSerializer.LoadFromFile(fullPath);
        string resolvedOutput = ResolveOutputDirectory(genModel, fullPath);
        string label = BuildDisplayLabel(genModel, resolvedOutput);
        return new GenerationConfigEntry(fullPath, genModel, resolvedOutput, label);
    }

    public IReadOnlyList<GenerationConfigEntry> DiscoverGenModelsForModel(string modelPath)
    {
        if (string.IsNullOrWhiteSpace(modelPath))
        {
            return [];
        }

        string fullModelPath = Path.GetFullPath(modelPath);
        string? modelDir = Path.GetDirectoryName(fullModelPath);
        if (string.IsNullOrEmpty(modelDir) || !Directory.Exists(modelDir))
        {
            return [];
        }

        var candidatePaths = new HashSet<string>(StringComparer.Ordinal);

        // 1. Check same directory as the model.
        foreach (string file in Directory.EnumerateFiles(modelDir, "*.genmodel.json", SearchOption.TopDirectoryOnly))
        {
            candidatePaths.Add(Path.GetFullPath(file));
        }

        // 2. Check immediate sibling folders (e.g. samples/Pilot.Inventory.EcsGenerated/*.genmodel.json).
        string? parentDir = Directory.GetParent(modelDir)?.FullName;
        if (!string.IsNullOrEmpty(parentDir) && Directory.Exists(parentDir))
        {
            foreach (string siblingDir in Directory.EnumerateDirectories(parentDir))
            {
                if (string.Equals(Path.GetFullPath(siblingDir), modelDir, StringComparison.Ordinal))
                {
                    continue;
                }

                try
                {
                    foreach (string file in Directory.EnumerateFiles(siblingDir, "*.genmodel.json", SearchOption.TopDirectoryOnly))
                    {
                        candidatePaths.Add(Path.GetFullPath(file));
                    }
                }
                catch
                {
                    // Skip unreadable sibling folders.
                }
            }
        }

        string defaultSiblingGenModel = GetDefaultGenModelPath(fullModelPath);
        var matches = new List<GenerationConfigEntry>();

        foreach (string candidate in candidatePaths.OrderBy(p => p, StringComparer.Ordinal))
        {
            try
            {
                var entry = LoadGenModelEntry(candidate);
                bool matchesByModelPath = false;
                if (!string.IsNullOrWhiteSpace(entry.GenModel.ModelPath))
                {
                    string baseDir = Path.GetDirectoryName(candidate) ?? string.Empty;
                    string resolvedRefModel = Path.IsPathRooted(entry.GenModel.ModelPath)
                        ? Path.GetFullPath(entry.GenModel.ModelPath)
                        : Path.GetFullPath(Path.Combine(baseDir, entry.GenModel.ModelPath));
                    matchesByModelPath = string.Equals(resolvedRefModel, fullModelPath, StringComparison.Ordinal);
                }

                bool isDefaultSibling = string.Equals(candidate, defaultSiblingGenModel, StringComparison.Ordinal);
                if (matchesByModelPath || isDefaultSibling)
                {
                    matches.Add(entry);
                }
            }
            catch
            {
                // Ignore invalid unrelated genmodel files during discovery.
            }
        }

        return matches;
    }

    public GenerationConfigEntry CreateAndSaveGenModel(
        string modelPath,
        string outputDirectory,
        GenerationTarget target,
        string? packageName = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);

        string fullModelPath = Path.GetFullPath(modelPath);
        string genModelPath = GetDefaultGenModelPath(fullModelPath);
        string genModelDir = Path.GetDirectoryName(genModelPath) ?? Directory.GetCurrentDirectory();
        string fullOutputDir = Path.GetFullPath(outputDirectory);

        string storedOutputDir = MakeRelativeIfInside(genModelDir, fullOutputDir);
        string safePackage = ToValidCSharpIdentifier(
            string.IsNullOrWhiteSpace(packageName)
                ? Path.GetFileNameWithoutExtension(fullModelPath)
                : packageName);

        var genModel = new GenModelDocument
        {
            SchemaVersion = GenModelDocument.CurrentSchemaVersion,
            ModelPath = Path.GetFileName(fullModelPath),
            Target = target,
            RootNamespace = $"{safePackage}.Generated",
            OutputDirectory = storedOutputDir,
            FactoryName = $"{safePackage}Factory",
            EmitDebugDeleteGuard = true
        };

        GenModelSerializer.SaveToFile(genModel, genModelPath);
        return LoadGenModelEntry(genModelPath);
    }

    public EditorValidationReport Validate(ModelDocument document, GenModelDocument? genModel = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        IReadOnlyList<ValidationDiagnostic> diagnostics = genModel is not null
            ? _pipeline.ValidateOnly(document, genModel)
            : _coreValidator.Validate(document).Diagnostics;

        var items = diagnostics
            .Select(d => DiagnosticTargetResolver.Resolve(document, d))
            .ToList();

        int errors = diagnostics.Count(d => d.Severity == ValidationSeverity.Error);
        int warnings = diagnostics.Count(d => d.Severity == ValidationSeverity.Warning);

        return new EditorValidationReport(items, errors, warnings);
    }

    public EditorGenerationReport GenerateInProcess(
        ModelDocument document,
        GenModelDocument genModel,
        string genModelPath)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(genModel);
        ArgumentException.ThrowIfNullOrWhiteSpace(genModelPath);

        string resolvedOutputDir = ResolveOutputDirectory(genModel, genModelPath);
        var inMemory = _pipeline.GenerateInMemory(document, genModel);

        var validationItems = inMemory.Diagnostics
            .Select(d => DiagnosticTargetResolver.Resolve(document, d))
            .ToList();
        int errorCount = inMemory.Diagnostics.Count(d => d.Severity == ValidationSeverity.Error);
        int warningCount = inMemory.Diagnostics.Count(d => d.Severity == ValidationSeverity.Warning);
        var validationReport = new EditorValidationReport(validationItems, errorCount, warningCount);

        if (!inMemory.Succeeded)
        {
            return new EditorGenerationReport(
                Succeeded: false,
                OutputDirectory: resolvedOutputDir,
                Target: genModel.Target,
                CreatedCount: 0,
                ModifiedCount: 0,
                UnchangedCount: 0,
                DeletedCount: 0,
                WrittenFiles: [],
                DeletedFiles: [],
                Validation: validationReport);
        }

        // Snapshot disk state before writing so we can report created, modified, and unchanged counts accurately.
        int created = 0;
        int modified = 0;
        int unchanged = 0;

        foreach (var file in inMemory.Files)
        {
            string relativeNormalized = file.RelativePath.Replace('\\', '/');
            string targetFilePath = Path.GetFullPath(Path.Combine(resolvedOutputDir, Path.Combine(relativeNormalized.Split('/'))));
            string normalizedNewContent = NormalizeLf(file.Content);

            if (!File.Exists(targetFilePath))
            {
                created++;
            }
            else
            {
                string existingContent = NormalizeLf(File.ReadAllText(targetFilePath, Utf8NoBom));
                if (string.Equals(existingContent, normalizedNewContent, StringComparison.Ordinal))
                {
                    unchanged++;
                }
                else
                {
                    modified++;
                }
            }
        }

        var writeReport = ManifestFileWriter.Write(resolvedOutputDir, genModel.Target, inMemory.Files);

        return new EditorGenerationReport(
            Succeeded: true,
            OutputDirectory: resolvedOutputDir,
            Target: genModel.Target,
            CreatedCount: created,
            ModifiedCount: modified,
            UnchangedCount: unchanged,
            DeletedCount: writeReport.DeletedOrphans.Count,
            WrittenFiles: writeReport.WrittenFiles,
            DeletedFiles: writeReport.DeletedOrphans,
            Validation: validationReport);
    }

    private static string BuildDisplayLabel(GenModelDocument genModel, string resolvedOutputDir)
    {
        string folderName = Path.GetFileName(resolvedOutputDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        if (string.IsNullOrWhiteSpace(folderName))
        {
            folderName = resolvedOutputDir;
        }

        return $"{FormatTargetFriendlyName(genModel.Target)} → {folderName}";
    }

    private static string MakeRelativeIfInside(string baseDir, string targetDir)
    {
        string normalizedBase = baseDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (targetDir.StartsWith(normalizedBase, StringComparison.Ordinal))
        {
            return Path.GetRelativePath(baseDir, targetDir).Replace('\\', '/');
        }

        return targetDir;
    }

    private static string ToValidCSharpIdentifier(string raw)
    {
        string snake = ModelDefaults.ToSnakeCase(raw);
        if (string.IsNullOrWhiteSpace(snake))
        {
            return "MiModelo";
        }

        var sb = new StringBuilder(snake.Length);
        bool upperNext = true;
        foreach (char c in snake)
        {
            if (c == '_')
            {
                upperNext = true;
                continue;
            }

            if (sb.Length == 0 && char.IsDigit(c))
            {
                sb.Append('M');
            }

            sb.Append(upperNext ? char.ToUpperInvariant(c) : c);
            upperNext = false;
        }

        return sb.Length == 0 ? "MiModelo" : sb.ToString();
    }

    private static string NormalizeLf(string text)
    {
        if (text.Contains('\r'))
        {
            text = text.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        }

        return text.EndsWith('\n') ? text : text + "\n";
    }
}
