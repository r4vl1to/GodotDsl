using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Core.Validation;
using Modeling.Generation;
using Modeling.Generation.Config;
using Modeling.Generation.Output;

namespace Modeling.Cli;

public static class CliApplication
{
    public const int ExitOk = 0;
    public const int ExitValidationFailed = 1;
    public const int ExitUsageOrIoError = 2;

    private static readonly JsonSerializerOptions JsonOutputOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        NewLine = "\n",
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter() }
    };

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        ArgumentNullException.ThrowIfNull(args);
        ArgumentNullException.ThrowIfNull(stdout);
        ArgumentNullException.ThrowIfNull(stderr);

        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            WriteUsage(stdout);
            return ExitOk;
        }

        string command = args[0];
        var tail = args.Skip(1).ToArray();

        return command switch
        {
            "validate" => RunValidate(tail, stdout, stderr),
            "generate" => RunGenerate(tail, stdout, stderr),
            _ => FailUsage(stderr, $"Comando desconocido '{command}'. Usa 'validate', 'generate' o '--help'.")
        };
    }

    private static int RunValidate(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? modelPath = null;
        string? genModelPath = null;
        string? profileName = null;
        string format = "text";
        bool warningsAsErrors = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--model":
                    if (!TryReadOptionValue(args, ref i, "--model", out modelPath, stderr)) return ExitUsageOrIoError;
                    break;
                case "--genmodel":
                    if (!TryReadOptionValue(args, ref i, "--genmodel", out genModelPath, stderr)) return ExitUsageOrIoError;
                    break;
                case "--profile":
                    if (!TryReadOptionValue(args, ref i, "--profile", out profileName, stderr)) return ExitUsageOrIoError;
                    break;
                case "--format":
                    if (!TryReadOptionValue(args, ref i, "--format", out var fmt, stderr)) return ExitUsageOrIoError;
                    format = fmt!;
                    break;
                case "--warnings-as-errors":
                    warningsAsErrors = true;
                    break;
                case "-h":
                case "--help":
                    WriteUsage(stdout);
                    return ExitOk;
                default:
                    return FailUsage(stderr, $"Argumento no reconocido en validate: '{args[i]}'.");
            }
        }

        if (!ValidateFormat(format, stderr))
        {
            return ExitUsageOrIoError;
        }

        if (genModelPath is not null && (modelPath is not null || profileName is not null))
        {
            return FailUsage(stderr, "Usa '--genmodel <ruta>' o bien '--model <ruta> [--profile friflo|oop]', pero no ambos a la vez.");
        }

        if (genModelPath is null && modelPath is null)
        {
            return FailUsage(stderr, "Debes indicar '--genmodel <ruta>' o '--model <ruta>'.");
        }

        try
        {
            IReadOnlyList<ValidationDiagnostic> diagnostics;
            string? targetLabel = null;

            if (genModelPath is not null)
            {
                var (model, genModel, _) = LoadFromGenModel(genModelPath);
                var pipeline = new ModelGenerationPipeline();
                diagnostics = pipeline.ValidateOnly(model, genModel);
                targetLabel = genModel.Target.ToString();
            }
            else if (profileName is not null)
            {
                if (!TryParseTarget(profileName, out var target))
                {
                    return FailUsage(stderr, $"Perfil desconocido '{profileName}'. Valores admitidos: friflo, oop.");
                }

                var model = LoadModelChecked(modelPath!);
                var syntheticGenModel = new GenModelDocument
                {
                    SchemaVersion = GenModelDocument.CurrentSchemaVersion,
                    Target = target,
                    RootNamespace = "Validation.Synthetic",
                    OutputDirectory = "Generated"
                };

                var pipeline = new ModelGenerationPipeline();
                diagnostics = pipeline.ValidateOnly(model, syntheticGenModel);
                targetLabel = target.ToString();
            }
            else
            {
                var model = LoadModelChecked(modelPath!);
                diagnostics = new ModelValidator().Validate(model).Diagnostics;
            }

            bool hasErrors = diagnostics.Any(d => d.Severity == ValidationSeverity.Error);
            bool hasWarnings = diagnostics.Any(d => d.Severity == ValidationSeverity.Warning);
            bool succeeded = !hasErrors && (!warningsAsErrors || !hasWarnings);

            EmitResult(stdout, "validate", succeeded, targetLabel, diagnostics, writeReport: null, format);
            return succeeded ? ExitOk : ExitValidationFailed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            stderr.WriteLine($"Error: {ex.Message}");
            return ExitUsageOrIoError;
        }
    }

    private static int RunGenerate(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? genModelPath = null;
        string? modelPath = null;
        string? targetName = null;
        string? outDir = null;
        string? rootNamespace = null;
        string? factoryName = null;
        bool emitDebugDeleteGuard = true;
        string format = "text";
        bool warningsAsErrors = false;

        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--genmodel":
                    if (!TryReadOptionValue(args, ref i, "--genmodel", out genModelPath, stderr)) return ExitUsageOrIoError;
                    break;
                case "--model":
                    if (!TryReadOptionValue(args, ref i, "--model", out modelPath, stderr)) return ExitUsageOrIoError;
                    break;
                case "--target":
                    if (!TryReadOptionValue(args, ref i, "--target", out targetName, stderr)) return ExitUsageOrIoError;
                    break;
                case "--out":
                    if (!TryReadOptionValue(args, ref i, "--out", out outDir, stderr)) return ExitUsageOrIoError;
                    break;
                case "--namespace":
                    if (!TryReadOptionValue(args, ref i, "--namespace", out rootNamespace, stderr)) return ExitUsageOrIoError;
                    break;
                case "--factory":
                    if (!TryReadOptionValue(args, ref i, "--factory", out factoryName, stderr)) return ExitUsageOrIoError;
                    break;
                case "--no-delete-guard":
                    emitDebugDeleteGuard = false;
                    break;
                case "--format":
                    if (!TryReadOptionValue(args, ref i, "--format", out var fmt, stderr)) return ExitUsageOrIoError;
                    format = fmt!;
                    break;
                case "--warnings-as-errors":
                    warningsAsErrors = true;
                    break;
                case "-h":
                case "--help":
                    WriteUsage(stdout);
                    return ExitOk;
                default:
                    return FailUsage(stderr, $"Argumento no reconocido en generate: '{args[i]}'.");
            }
        }

        if (!ValidateFormat(format, stderr))
        {
            return ExitUsageOrIoError;
        }

        bool hasExplicitFlags = modelPath is not null || targetName is not null || outDir is not null || rootNamespace is not null || factoryName is not null;
        if (genModelPath is not null && hasExplicitFlags)
        {
            return FailUsage(stderr, "Usa '--genmodel <ruta>' o flags explícitos ('--model', '--target', '--out', '--namespace'), no ambos.");
        }

        if (genModelPath is null && (modelPath is null || targetName is null || outDir is null || rootNamespace is null))
        {
            return FailUsage(stderr, "Debes indicar '--genmodel <ruta>' o los 4 flags obligatorios: '--model', '--target', '--out' y '--namespace'.");
        }

        try
        {
            ModelDocument model;
            GenModelDocument genModel;
            string? baseDir = null;

            if (genModelPath is not null)
            {
                (model, genModel, baseDir) = LoadFromGenModel(genModelPath);
            }
            else
            {
                if (!TryParseTarget(targetName!, out var target))
                {
                    return FailUsage(stderr, $"Target desconocido '{targetName}'. Valores admitidos: friflo, oop.");
                }

                model = LoadModelChecked(modelPath!);
                genModel = new GenModelDocument
                {
                    SchemaVersion = GenModelDocument.CurrentSchemaVersion,
                    Target = target,
                    RootNamespace = rootNamespace!,
                    OutputDirectory = outDir!,
                    FactoryName = factoryName,
                    EmitDebugDeleteGuard = emitDebugDeleteGuard
                };
            }

            var pipeline = new ModelGenerationPipeline();

            if (warningsAsErrors)
            {
                var preDiagnostics = pipeline.ValidateOnly(model, genModel);
                if (preDiagnostics.Any(d => d.Severity is ValidationSeverity.Error or ValidationSeverity.Warning))
                {
                    EmitResult(stdout, "generate", false, genModel.Target.ToString(), preDiagnostics, writeReport: null, format);
                    return ExitValidationFailed;
                }
            }

            var result = pipeline.GenerateToDirectory(model, genModel, baseDir);
            EmitResult(stdout, "generate", result.Succeeded, genModel.Target.ToString(), result.Diagnostics, result.WriteReport, format);
            return result.Succeeded ? ExitOk : ExitValidationFailed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            stderr.WriteLine($"Error: {ex.Message}");
            return ExitUsageOrIoError;
        }
    }

    private static (ModelDocument Model, GenModelDocument GenModel, string BaseDir) LoadFromGenModel(string genModelPath)
    {
        string fullGenModelPath = Path.GetFullPath(genModelPath);
        if (!File.Exists(fullGenModelPath))
        {
            throw new FileNotFoundException($"No se encontró el archivo genmodel: '{fullGenModelPath}'.", fullGenModelPath);
        }

        var genModel = GenModelSerializer.LoadFromFile(fullGenModelPath);
        if (string.IsNullOrWhiteSpace(genModel.ModelPath))
        {
            throw new InvalidOperationException($"El archivo genmodel '{fullGenModelPath}' no define 'modelPath'.");
        }

        string baseDir = Path.GetDirectoryName(fullGenModelPath)!;
        string resolvedModelPath = Path.IsPathRooted(genModel.ModelPath)
            ? genModel.ModelPath
            : Path.GetFullPath(Path.Combine(baseDir, genModel.ModelPath));

        var model = LoadModelChecked(resolvedModelPath);
        return (model, genModel, baseDir);
    }

    private static ModelDocument LoadModelChecked(string modelPath)
    {
        string fullModelPath = Path.GetFullPath(modelPath);
        if (!File.Exists(fullModelPath))
        {
            throw new FileNotFoundException($"No se encontró el archivo de modelo: '{fullModelPath}'.", fullModelPath);
        }

        return ModelSerializer.LoadFromFile(fullModelPath);
    }

    private static bool TryParseTarget(string value, out GenerationTarget target)
    {
        switch (value.Trim().ToLowerInvariant())
        {
            case "friflo":
            case "frifloecs":
            case "ecs":
                target = GenerationTarget.FrifloEcs;
                return true;
            case "oop":
            case "minimaloop":
                target = GenerationTarget.MinimalOop;
                return true;
            default:
                target = default;
                return false;
        }
    }

    private static bool TryReadOptionValue(string[] args, ref int index, string optionName, out string? value, TextWriter stderr)
    {
        if (index + 1 >= args.Length)
        {
            stderr.WriteLine($"Error de uso: falta valor para la opción '{optionName}'.");
            value = null;
            return false;
        }

        index++;
        value = args[index];
        return true;
    }

    private static bool ValidateFormat(string format, TextWriter stderr)
    {
        if (string.Equals(format, "text", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        stderr.WriteLine($"Error de uso: formato '{format}' no admitido. Usa 'text' o 'json'.");
        return false;
    }

    private static int FailUsage(TextWriter stderr, string message)
    {
        stderr.WriteLine($"Error de uso: {message}");
        return ExitUsageOrIoError;
    }

    private static void EmitResult(
        TextWriter stdout,
        string command,
        bool succeeded,
        string? target,
        IReadOnlyList<ValidationDiagnostic> diagnostics,
        ManifestWriteReport? writeReport,
        string format)
    {
        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase))
        {
            var payload = new CliJsonOutput(
                command,
                succeeded,
                target,
                diagnostics.Select(d => new CliDiagnosticOutput(
                    d.Severity.ToString(),
                    d.Code,
                    d.ElementId,
                    d.ElementKind,
                    d.ElementName,
                    d.Message)).ToList(),
                writeReport?.WrittenFiles,
                writeReport?.DeletedOrphans,
                writeReport?.ManifestPath);

            stdout.WriteLine(JsonSerializer.Serialize(payload, JsonOutputOptions));
            return;
        }

        foreach (var d in diagnostics)
        {
            string sev = d.Severity == ValidationSeverity.Error ? "ERROR" : "WARN ";
            stdout.WriteLine($"[{sev}] {d.Code} ({d.ElementKind} {d.ElementId}): {d.Message}");
        }

        if (command == "validate")
        {
            int errors = diagnostics.Count(d => d.Severity == ValidationSeverity.Error);
            int warnings = diagnostics.Count(d => d.Severity == ValidationSeverity.Warning);
            string profileSuffix = target is not null ? $" (perfil {target})" : "";
            stdout.WriteLine(succeeded
                ? $"OK: validación completada{profileSuffix} ({errors} errores, {warnings} avisos)."
                : $"FAIL: validación fallida{profileSuffix} ({errors} errores, {warnings} avisos).");
        }
        else if (succeeded && writeReport is not null)
        {
            stdout.WriteLine(
                $"OK: generados {writeReport.WrittenFiles.Count} archivo(s) ({target}), " +
                $"{writeReport.DeletedOrphans.Count} huérfano(s) eliminado(s). Manifiesto: {writeReport.ManifestPath}");
        }
        else
        {
            int errors = diagnostics.Count(d => d.Severity == ValidationSeverity.Error);
            int warnings = diagnostics.Count(d => d.Severity == ValidationSeverity.Warning);
            stdout.WriteLine($"FAIL: generación cancelada ({errors} errores, {warnings} avisos). No se modificaron archivos.");
        }
    }

    private static void WriteUsage(TextWriter stdout)
    {
        stdout.WriteLine("Uso: Modeling.Cli <validate|generate> [opciones]");
        stdout.WriteLine();
        stdout.WriteLine("Comandos:");
        stdout.WriteLine("  validate --genmodel <ruta> [--format text|json] [--warnings-as-errors]");
        stdout.WriteLine("  validate --model <ruta> [--profile friflo|oop] [--format text|json] [--warnings-as-errors]");
        stdout.WriteLine("  generate --genmodel <ruta> [--format text|json] [--warnings-as-errors]");
        stdout.WriteLine("  generate --model <ruta> --target friflo|oop --out <dir> --namespace <ns> [--factory <nombre>] [--no-delete-guard] [--format text|json] [--warnings-as-errors]");
        stdout.WriteLine();
        stdout.WriteLine("Códigos de salida: 0 = OK, 1 = error de validación, 2 = error de argumentos/E/S/JSON.");
    }

    private sealed record CliJsonOutput(
        string Command,
        bool Succeeded,
        string? Target,
        IReadOnlyList<CliDiagnosticOutput> Diagnostics,
        IReadOnlyList<string>? WrittenFiles,
        IReadOnlyList<string>? DeletedOrphans,
        string? ManifestPath);

    private sealed record CliDiagnosticOutput(
        string Severity,
        string Code,
        string ElementId,
        string ElementKind,
        string? ElementName,
        string Message);
}
