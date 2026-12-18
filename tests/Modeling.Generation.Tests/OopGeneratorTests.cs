using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Generation;
using Modeling.Generation.Config;
using Pilot.Inventory.OopGenerated.Generated;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class OopGeneratorTests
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

    private static ModelDocument LoadPilotModel() =>
        ModelSerializer.LoadFromFile(Path.Combine(GetRepoRoot(), "samples", "Pilot.Inventory", "inventory.model.json"));

    private static GenModelDocument CreateOopGenModel(string outputDirectory = "Generated") => new()
    {
        SchemaVersion = 1,
        Target = GenerationTarget.MinimalOop,
        RootNamespace = "Pilot.Inventory.OopGenerated.Generated",
        OutputDirectory = outputDirectory,
        FactoryName = "InventoryFactory"
    };

    [Fact]
    public void MinimalOop_IsDeterministic_HasZeroFrifloReferences_AndUsesSameIrAsEcs()
    {
        var pipeline = new ModelGenerationPipeline();
        var model = LoadPilotModel();
        var oopGenModel = CreateOopGenModel();
        var ecsGenModel = new GenModelDocument
        {
            SchemaVersion = 1,
            Target = GenerationTarget.FrifloEcs,
            RootNamespace = "Pilot.Inventory.OopGenerated.Generated",
            OutputDirectory = "Generated",
            FactoryName = "InventoryFactory"
        };

        var oopRun1 = pipeline.GenerateInMemory(model, oopGenModel);
        var oopRun2 = pipeline.GenerateInMemory(model, oopGenModel);
        var ecsRun = pipeline.GenerateInMemory(model, ecsGenModel);

        Assert.True(oopRun1.Succeeded, string.Join("\n", oopRun1.Diagnostics));
        Assert.True(oopRun2.Succeeded);
        Assert.True(ecsRun.Succeeded);

        // Exact same IR structure built for both targets
        Assert.Equal(ecsRun.IrModel!.Package.Enums.Count, oopRun1.IrModel!.Package.Enums.Count);
        Assert.Equal(ecsRun.IrModel.Package.Classes.Count, oopRun1.IrModel.Package.Classes.Count);

        Assert.Equal(oopRun1.Files.Count, oopRun2.Files.Count);
        for (int i = 0; i < oopRun1.Files.Count; i++)
        {
            Assert.Equal(oopRun1.Files[i].RelativePath, oopRun2.Files[i].RelativePath);
            Assert.Equal(oopRun1.Files[i].Content, oopRun2.Files[i].Content);
            Assert.DoesNotContain("\r", oopRun1.Files[i].Content);
            Assert.EndsWith("\n", oopRun1.Files[i].Content);
            Assert.DoesNotContain("Friflo", oopRun1.Files[i].Content, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void CommittedOopPilotGeneratedFolder_MatchesPipelineOutputByteForByte_WithZeroManualEdits()
    {
        string repoRoot = GetRepoRoot();
        string projectDir = Path.Combine(repoRoot, "samples", "Pilot.Inventory.OopGenerated");
        string genModelPath = Path.Combine(projectDir, "inventory.genmodel.json");
        string committedGeneratedDir = Path.Combine(projectDir, "Generated");

        var genModel = GenModelSerializer.LoadFromFile(genModelPath);
        string modelPath = Path.GetFullPath(Path.Combine(projectDir, genModel.ModelPath!));
        var model = ModelSerializer.LoadFromFile(modelPath);

        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl-oop-sync-{Guid.NewGuid():N}");
        try
        {
            var tempGenModel = GenModelSerializer.Deserialize(GenModelSerializer.Serialize(genModel));
            tempGenModel.OutputDirectory = tempDir;

            var pipeline = new ModelGenerationPipeline();
            var result = pipeline.GenerateToDirectory(model, tempGenModel);
            Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));

            var expectedFiles = Directory.GetFiles(tempDir, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(tempDir, p).Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            var actualFiles = Directory.GetFiles(committedGeneratedDir, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(committedGeneratedDir, p).Replace('\\', '/'))
                .OrderBy(p => p, StringComparer.Ordinal)
                .ToList();

            Assert.Equal(expectedFiles, actualFiles);

            foreach (var relPath in expectedFiles)
            {
                byte[] expectedBytes = File.ReadAllBytes(Path.Combine(tempDir, relPath));
                byte[] actualBytes = File.ReadAllBytes(Path.Combine(committedGeneratedDir, relPath));
                Assert.Equal(expectedBytes, actualBytes);
            }
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void MinimalOop_SupportsNonUniqueAndOrderedReferences_UsingListInsteadOfHashSet()
    {
        var model = LoadPilotModel();
        model.Package.FindClass("cls_character")!.References.Add(new ReferenceDefinition
        {
            Id = "ref_char_wishlist",
            Name = "Wishlist",
            TargetClassId = "cls_item",
            Cardinality = ReferenceCardinality.ZeroOrMany,
            IsContainment = false,
            DeletePolicy = DeletePolicy.Orphan,
            IsUnique = false,
            IsOrdered = true,
            SerializationKey = "inv.wishlist",
            TargetFieldSerializationKey = "item"
        });

        var pipeline = new ModelGenerationPipeline();
        var result = pipeline.GenerateInMemory(model, CreateOopGenModel());

        Assert.True(result.Succeeded, string.Join("\n", result.Diagnostics));
        var charFile = Assert.Single(result.Files, f => f.RelativePath == "Classes/Character.g.cs");
        Assert.Contains("List<global::Pilot.Inventory.OopGenerated.Generated.Item> _wishlist = new();", charFile.Content);
        Assert.Contains("IReadOnlyList<global::Pilot.Inventory.OopGenerated.Generated.Item> Wishlist => _wishlist;", charFile.Content);
    }

    [Fact]
    public void GeneratedOop_RuntimeMutableMarker_AndFlattenedPropertiesWorkAsExpected()
    {
        var context = new InventoryContext();
        var hero = InventoryFactory.CreateCharacter(context, "c_aria", "Aria", 5, 100, 250);

        Assert.Equal("c_aria", hero.Code);
        Assert.Equal("Aria", hero.DisplayName);
        Assert.Equal(5, hero.Level);
        Assert.Equal(250, hero.Coins);

        Assert.False(InventoryFactory.HasQuestBound(hero));
        InventoryFactory.AddQuestBound(hero);
        Assert.True(InventoryFactory.HasQuestBound(hero));
        Assert.True(hero.IsQuestBound);
        InventoryFactory.RemoveQuestBound(hero);
        Assert.False(InventoryFactory.HasQuestBound(hero));
    }
}
