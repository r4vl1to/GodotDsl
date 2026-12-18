using System.Diagnostics;
using System.Text;
using Modeling.Core.Model;
using Modeling.Edit.Generation;
using Modeling.Generation.Config;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class GeneratedEditorModelCompilationTests
{
    [Theory]
    [InlineData(GenerationTarget.FrifloEcs)]
    [InlineData(GenerationTarget.MinimalOop)]
    public void NewModelCreatedFromEditor_GeneratesAndCompilesWithZeroErrorsAndZeroWarnings(GenerationTarget target)
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_compile_test_{target}_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);

            // 1. Build a brand-new model exclusively through ModelEditingService (just like in the visual editor).
            var editing = new ModelEditingService();
            editing.CreateNew("Aventura");

            var baseEntityId = editing.AddClass("Entidad", isAbstract: true).ElementId!;
            editing.AddAttribute(baseEntityId, "Nombre", "dt_string");

            var guildId = editing.AddClass("Gremio", baseClassId: baseEntityId).ElementId!;
            editing.AddAttribute(guildId, "Capacidad", "dt_int32");

            var itemId = editing.AddClass("Objeto", baseClassId: baseEntityId).ElementId!;
            editing.AddAttribute(itemId, "Peso", "dt_int32");

            var heroId = editing.AddClass("Heroe", baseClassId: baseEntityId).ElementId!;
            editing.AddAttribute(heroId, "Nivel", "dt_int32");
            editing.AddAttribute(heroId, "Activo", "dt_bool");
            var healthAttrId = editing.AddAttribute(heroId, "Salud", "dt_double").ElementId!;
            editing.UpdateAttribute(heroId, healthAttrId, "dt_double", isNullable: true, defaultValue: null);

            editing.AddReference(heroId, "Gremio", guildId, ReferenceCardinality.ZeroOrOne, isContainment: false);
            editing.AddReference(heroId, "Mochila", itemId, ReferenceCardinality.ZeroOrMany, isContainment: true);
            editing.AddReference(heroId, "Favoritos", itemId, ReferenceCardinality.ZeroOrMany, isContainment: false);

            string modelPath = Path.Combine(tempDir, "aventura.model.json");
            editing.SaveAs(modelPath);

            // 2. Configure generation and run in-process generation.
            var genService = new EditorGenerationService();
            string outputDir = Path.Combine(tempDir, $"Generated_{target}");
            var config = genService.CreateAndSaveGenModel(modelPath, outputDir, target, "Aventura");
            var report = genService.GenerateInProcess(editing.Document!, config.GenModel, config.GenModelPath);

            Assert.True(
                report.Succeeded,
                $"Generation failed for {target}:\n{string.Join("\n", report.Validation.Items.Select(i => i.Diagnostic.Message))}");
            Assert.NotEmpty(report.WrittenFiles);

            // 3. Compile all generated *.g.cs files with the real .NET C# compiler (-nullable:enable -warnaserror).
            string[] sourceFiles = Directory.GetFiles(outputDir, "*.g.cs", SearchOption.AllDirectories)
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToArray();
            Assert.NotEmpty(sourceFiles);

            string outputAssembly = Path.Combine(tempDir, $"Aventura.{target}.dll");
            var compileResult = CompileWithDotNetCsc(sourceFiles, outputAssembly, includeFrifloReferences: target == GenerationTarget.FrifloEcs);

            Assert.True(
                compileResult.ExitCode == 0,
                $"C# compilation failed for {target} (exit {compileResult.ExitCode}):\nSTDOUT:\n{compileResult.StdOut}\nSTDERR:\n{compileResult.StdErr}");
            Assert.True(File.Exists(outputAssembly), $"Expected compiled assembly '{outputAssembly}' to exist.");
            Assert.DoesNotContain("warning CS", compileResult.StdOut, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("warning CS", compileResult.StdErr, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    private sealed record CompileResult(int ExitCode, string StdOut, string StdErr);

    private static CompileResult CompileWithDotNetCsc(
        string[] sourceFiles,
        string outputAssemblyPath,
        bool includeFrifloReferences)
    {
        string dotnetRoot = ResolveDotNetRoot();
        string dotnetExe = Path.Combine(dotnetRoot, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        Assert.True(File.Exists(dotnetExe), $"Could not locate dotnet executable at '{dotnetExe}'.");

        string cscDll = ResolveCscDll(dotnetRoot);
        var referenceAssemblies = ResolveFrameworkReferenceAssemblies(dotnetRoot);

        if (includeFrifloReferences)
        {
            string baseDir = AppContext.BaseDirectory;
            string[] extraDlls =
            [
                "Runtime.Friflo.dll",
                "Friflo.Engine.ECS.dll",
                "Friflo.Json.Fliox.Annotation.dll",
                "Friflo.Json.Burst.dll"
            ];

            foreach (string dllName in extraDlls)
            {
                string fullPath = Path.Combine(baseDir, dllName);
                if (File.Exists(fullPath))
                {
                    referenceAssemblies.Add(fullPath);
                }
            }
        }

        string responseFile = outputAssemblyPath + ".rsp";
        var rsp = new StringBuilder();
        rsp.AppendLine("-nologo");
        rsp.AppendLine("-target:library");
        rsp.AppendLine("-nullable:enable");
        rsp.AppendLine("-langversion:latest");
        rsp.AppendLine("-warn:11");
        rsp.AppendLine("-nowarn:1701,1702");
        rsp.AppendLine("-warnaserror");
        rsp.AppendLine("-deterministic");
        rsp.AppendLine($"-out:\"{outputAssemblyPath}\"");

        foreach (string reference in referenceAssemblies.Distinct(StringComparer.Ordinal))
        {
            rsp.AppendLine($"-r:\"{reference}\"");
        }

        foreach (string sourceFile in sourceFiles)
        {
            rsp.AppendLine($"\"{sourceFile}\"");
        }

        File.WriteAllText(responseFile, rsp.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        var psi = new ProcessStartInfo
        {
            FileName = dotnetExe,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add("exec");
        psi.ArgumentList.Add(cscDll);
        psi.ArgumentList.Add($"@{responseFile}");

        using var process = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start dotnet csc compiler process.");

        string stdOut = process.StandardOutput.ReadToEnd();
        string stdErr = process.StandardError.ReadToEnd();
        process.WaitForExit();

        return new CompileResult(process.ExitCode, stdOut, stdErr);
    }

    private static string ResolveDotNetRoot()
    {
        // typeof(object).Assembly.Location is <dotnetRoot>/shared/Microsoft.NETCore.App/<ver>/System.Private.CoreLib.dll
        string coreLibDir = Path.GetDirectoryName(typeof(object).Assembly.Location)
            ?? throw new InvalidOperationException("Unable to locate CoreLib directory.");
        var rootDir = Directory.GetParent(coreLibDir)?.Parent?.Parent
            ?? throw new InvalidOperationException($"Unable to derive dotnet root from '{coreLibDir}'.");
        return rootDir.FullName;
    }

    private static string ResolveCscDll(string dotnetRoot)
    {
        string sdkRoot = Path.Combine(dotnetRoot, "sdk");
        Assert.True(Directory.Exists(sdkRoot), $"Expected SDK directory at '{sdkRoot}'.");

        string? csc = Directory.GetDirectories(sdkRoot)
            .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
            .Select(d => Path.Combine(d, "Roslyn", "bincore", "csc.dll"))
            .FirstOrDefault(File.Exists);

        Assert.False(string.IsNullOrWhiteSpace(csc), $"Could not find Roslyn csc.dll under '{sdkRoot}'.");
        return csc!;
    }

    private static List<string> ResolveFrameworkReferenceAssemblies(string dotnetRoot)
    {
        // Prefer official ref packs (Microsoft.NETCore.App.Ref), falling back to runtime shared assemblies.
        string refPackRoot = Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref");
        if (Directory.Exists(refPackRoot))
        {
            string? refDir = Directory.GetDirectories(refPackRoot)
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                .SelectMany(d =>
                {
                    string r = Path.Combine(d, "ref");
                    return Directory.Exists(r) ? Directory.GetDirectories(r) : [];
                })
                .OrderByDescending(d => Path.GetFileName(d), StringComparer.Ordinal)
                .FirstOrDefault();

            if (!string.IsNullOrEmpty(refDir))
            {
                return Directory.GetFiles(refDir, "*.dll", SearchOption.TopDirectoryOnly).ToList();
            }
        }

        string runtimeDir = Path.GetDirectoryName(typeof(object).Assembly.Location)!;
        return Directory.GetFiles(runtimeDir, "System*.dll", SearchOption.TopDirectoryOnly)
            .Concat(Directory.GetFiles(runtimeDir, "mscorlib.dll", SearchOption.TopDirectoryOnly))
            .Concat(Directory.GetFiles(runtimeDir, "netstandard.dll", SearchOption.TopDirectoryOnly))
            .ToList();
    }
}
