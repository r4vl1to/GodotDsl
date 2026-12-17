using System.Text.Json;
using Modeling.Cli;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Generation.Output;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class ModelingCliTests
{
    private static string GetRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GodotDsl.sln")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root containing GodotDsl.sln.");
    }

    private static (int ExitCode, string Stdout, string Stderr) InvokeCli(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        int code = CliApplication.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Fact]
    public void Validate_ModelAndProfiles_AndJsonFormat_ReturnExit0()
    {
        string repoRoot = GetRepoRoot();
        string modelPath = Path.Combine(repoRoot, "samples", "Pilot.Inventory", "inventory.model.json");
        string ecsGenModel = Path.Combine(repoRoot, "samples", "Pilot.Inventory.EcsGenerated", "inventory.genmodel.json");
        string oopGenModel = Path.Combine(repoRoot, "samples", "Pilot.Inventory.OopGenerated", "inventory.genmodel.json");

        var coreOnly = InvokeCli("validate", "--model", modelPath);
        Assert.Equal(CliApplication.ExitOk, coreOnly.ExitCode);
        Assert.Contains("OK:", coreOnly.Stdout);

        var frifloJson = InvokeCli("validate", "--model", modelPath, "--profile", "friflo", "--format", "json");
        Assert.Equal(CliApplication.ExitOk, frifloJson.ExitCode);
        using (var doc = JsonDocument.Parse(frifloJson.Stdout))
        {
            Assert.True(doc.RootElement.GetProperty("succeeded").GetBoolean());
            Assert.Equal("FrifloEcs", doc.RootElement.GetProperty("target").GetString());
        }

        var ecsGen = InvokeCli("validate", "--genmodel", ecsGenModel);
        Assert.Equal(CliApplication.ExitOk, ecsGen.ExitCode);

        var oopGen = InvokeCli("validate", "--genmodel", oopGenModel);
        Assert.Equal(CliApplication.ExitOk, oopGen.ExitCode);
    }

    [Fact]
    public void Generate_WithExplicitFlags_WritesFilesAndManifest_ForBothTargets()
    {
        string modelPath = Path.Combine(GetRepoRoot(), "samples", "Pilot.Inventory", "inventory.model.json");
        string tempRoot = Path.Combine(Path.GetTempPath(), $"godotdsl-cli-gen-{Guid.NewGuid():N}");
        string ecsOut = Path.Combine(tempRoot, "ecs");
        string oopOut = Path.Combine(tempRoot, "oop");

        try
        {
            var ecsRun = InvokeCli(
                "generate",
                "--model", modelPath,
                "--target", "friflo",
                "--out", ecsOut,
                "--namespace", "CliTest.Ecs");
            Assert.Equal(CliApplication.ExitOk, ecsRun.ExitCode);
            Assert.True(File.Exists(Path.Combine(ecsOut, GenerationManifest.DefaultFileName)));
            Assert.True(File.Exists(Path.Combine(ecsOut, "InventoryFactory.g.cs")));
            Assert.True(File.Exists(Path.Combine(ecsOut, "InventorySerialization.g.cs")));

            var oopRun = InvokeCli(
                "generate",
                "--model", modelPath,
                "--target", "oop",
                "--out", oopOut,
                "--namespace", "CliTest.Oop");
            Assert.Equal(CliApplication.ExitOk, oopRun.ExitCode);
            Assert.True(File.Exists(Path.Combine(oopOut, GenerationManifest.DefaultFileName)));
            Assert.True(File.Exists(Path.Combine(oopOut, "Classes", "Character.g.cs")));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void Cli_ReturnsExit1OnValidationError_AndWarningsAsErrors_AndDoesNotWriteFiles()
    {
        string tempRoot = Path.Combine(Path.GetTempPath(), $"godotdsl-cli-fail-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempRoot);

            // Invalid model: IsCollection = true
            var invalidModel = ModelSerializer.LoadFromFile(
                Path.Combine(GetRepoRoot(), "samples", "Pilot.Inventory", "inventory.model.json"));
            invalidModel.Package.FindClass("cls_guild")!.Attributes[0].IsCollection = true;
            string invalidModelPath = Path.Combine(tempRoot, "invalid.model.json");
            ModelSerializer.SaveToFile(invalidModel, invalidModelPath);

            string outDir = Path.Combine(tempRoot, "Generated");
            var failGen = InvokeCli(
                "generate",
                "--model", invalidModelPath,
                "--target", "friflo",
                "--out", outDir,
                "--namespace", "CliTest.Fail");

            Assert.Equal(CliApplication.ExitValidationFailed, failGen.ExitCode);
            Assert.False(Directory.Exists(outDir));

            // Warnings-as-errors with O(N) hint > 100
            string validModelPath = Path.Combine(GetRepoRoot(), "samples", "Pilot.Inventory", "inventory.model.json");
            string warnGenModelPath = Path.Combine(tempRoot, "warn.genmodel.json");
            File.WriteAllText(warnGenModelPath, $$"""
            {
              "schemaVersion": 1,
              "modelPath": "{{validModelPath.Replace("\\", "\\\\")}}",
              "target": "FrifloEcs",
              "rootNamespace": "CliTest.Warn",
              "outputDirectory": "WarnOut",
              "expectedMaxRelations": {
                "vrel_character_inventory_stacks": 150
              }
            }
            """);

            var warnOk = InvokeCli("validate", "--genmodel", warnGenModelPath);
            Assert.Equal(CliApplication.ExitOk, warnOk.ExitCode);
            Assert.Contains("FRIFLO_RELATION_CARDINALITY_HIGH", warnOk.Stdout);

            var warnAsError = InvokeCli("generate", "--genmodel", warnGenModelPath, "--warnings-as-errors");
            Assert.Equal(CliApplication.ExitValidationFailed, warnAsError.ExitCode);
            Assert.False(Directory.Exists(Path.Combine(tempRoot, "WarnOut")));
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }

    [Fact]
    public void Cli_ReturnsExit2OnUsageOrMissingFileOrInvalidJson()
    {
        var unknownCmd = InvokeCli("nope");
        Assert.Equal(CliApplication.ExitUsageOrIoError, unknownCmd.ExitCode);

        var missingArgs = InvokeCli("validate");
        Assert.Equal(CliApplication.ExitUsageOrIoError, missingArgs.ExitCode);

        var missingFile = InvokeCli("validate", "--model", "/tmp/does-not-exist-godotdsl-12345.model.json");
        Assert.Equal(CliApplication.ExitUsageOrIoError, missingFile.ExitCode);

        string badJsonPath = Path.Combine(Path.GetTempPath(), $"godotdsl-bad-{Guid.NewGuid():N}.model.json");
        try
        {
            File.WriteAllText(badJsonPath, "{ broken json");
            var badJson = InvokeCli("validate", "--model", badJsonPath);
            Assert.Equal(CliApplication.ExitUsageOrIoError, badJson.ExitCode);
        }
        finally
        {
            if (File.Exists(badJsonPath))
            {
                File.Delete(badJsonPath);
            }
        }
    }
}
