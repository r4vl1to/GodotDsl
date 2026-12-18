using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Core.Validation;
using Modeling.Edit.Generation;
using Modeling.Edit.Onboarding;
using Modeling.Edit.Validation;
using Modeling.Generation.Config;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class StageCValidationGenerationAndFirstStepsTests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    [Fact]
    public void FirstStepsTracker_TracksAllFourStepsInOrder_FromNewModelToSaved()
    {
        string tempDir = CreateTempDir();
        try
        {
            var service = new ModelEditingService();
            service.CreateNew("JuegoNuevo");

            // Step 1 active: create class
            var s1 = FirstStepsTracker.Evaluate(service);
            Assert.False(s1.AllCompleted);
            Assert.True(s1.Steps[0].IsCurrent);
            Assert.False(s1.Steps[0].IsCompleted);

            // Add class -> Step 1 done, Step 2 active
            var clsId = service.AddClass("Heroe").ElementId!;
            var s2 = FirstStepsTracker.Evaluate(service);
            Assert.True(s2.Steps[0].IsCompleted);
            Assert.True(s2.Steps[1].IsCurrent);

            // Add attribute -> Step 2 done, Step 3 active
            service.AddAttribute(clsId, "Nombre", "dt_string");
            var s3 = FirstStepsTracker.Evaluate(service);
            Assert.True(s3.Steps[1].IsCompleted);
            Assert.True(s3.Steps[2].IsCurrent);

            // Add reference -> Step 3 done, Step 4 active (unsaved)
            var itemId = service.AddClass("Objeto").ElementId!;
            service.AddReference(clsId, "Arma", itemId);
            var s4 = FirstStepsTracker.Evaluate(service);
            Assert.True(s4.Steps[2].IsCompleted);
            Assert.True(s4.Steps[3].IsCurrent);
            Assert.False(s4.AllCompleted);

            // Save -> all 4 steps done!
            service.SaveAs(Path.Combine(tempDir, "juego.model.json"));
            var sDone = FirstStepsTracker.Evaluate(service);
            Assert.True(sDone.AllCompleted);
            Assert.All(sDone.Steps, step =>
            {
                Assert.True(step.IsCompleted);
                Assert.False(step.IsCurrent);
            });
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void DiagnosticTargetResolver_ResolvesClassAttributeReferenceComponentGroupAndValueRelation()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);

        var clsTarget = DiagnosticTargetResolver.Resolve(
            doc, new ValidationDiagnostic(ValidationSeverity.Error, "E", "msg", "cls_character", "Class", "Character"));
        Assert.Equal("cls_character", clsTarget.ClassId);
        Assert.Null(clsTarget.MemberId);

        var attrTarget = DiagnosticTargetResolver.Resolve(
            doc, new ValidationDiagnostic(ValidationSeverity.Error, "E", "msg", "attr_char_level", "Attribute", "Level"));
        Assert.Equal("cls_character", attrTarget.ClassId);
        Assert.Equal("attr_char_level", attrTarget.MemberId);

        var refTarget = DiagnosticTargetResolver.Resolve(
            doc, new ValidationDiagnostic(ValidationSeverity.Error, "E", "msg", "ref_character_guild", "Reference", "Guild"));
        Assert.Equal("cls_character", refTarget.ClassId);
        Assert.Equal("ref_character_guild", refTarget.MemberId);

        var grpTarget = DiagnosticTargetResolver.Resolve(
            doc, new ValidationDiagnostic(ValidationSeverity.Error, "E", "msg", "grp_character_stats", "ComponentGroup", "CharacterStats"));
        Assert.Equal("cls_character", grpTarget.ClassId);

        var vrelTarget = DiagnosticTargetResolver.Resolve(
            doc, new ValidationDiagnostic(ValidationSeverity.Error, "E", "msg", "vrel_character_inventory_stacks", "ValueRelation", "InventoryStacks"));
        Assert.Equal("cls_character", vrelTarget.ClassId);

        var enumTarget = DiagnosticTargetResolver.Resolve(
            doc, new ValidationDiagnostic(ValidationSeverity.Error, "E", "msg", "enum_item_rarity", "Enum", "ItemRarity"));
        Assert.Null(enumTarget.ClassId);
    }

    [Fact]
    public void GenerateInProcess_NewModelWithOneTimeConfig_ReportsCreatedUnchangedModifiedAndDeletedCounts()
    {
        string tempDir = CreateTempDir();
        try
        {
            var editing = new ModelEditingService();
            editing.CreateNew("MiJuego");
            var heroId = editing.AddClass("Heroe").ElementId!;
            var itemId = editing.AddClass("Objeto").ElementId!;
            editing.AddAttribute(heroId, "Nombre", "dt_string");
            editing.AddReference(heroId, "Arma", itemId);

            string modelPath = Path.Combine(tempDir, "mi_juego.model.json");
            editing.SaveAs(modelPath);

            var genService = new EditorGenerationService();

            // Initially no genmodel exists -> discovery returns empty
            Assert.Empty(genService.DiscoverGenModelsForModel(modelPath));

            // One-time setup creates sibling .genmodel.json remembered on next load
            string outputDir = Path.Combine(tempDir, "CodigoGenerado");
            var config = genService.CreateAndSaveGenModel(modelPath, outputDir, GenerationTarget.MinimalOop, "MiJuego");
            Assert.True(File.Exists(config.GenModelPath));
            Assert.Equal(Path.GetFullPath(outputDir), config.ResolvedOutputDirectory);
            Assert.Single(genService.DiscoverGenModelsForModel(modelPath));

            // 1st run: all files created
            var run1 = genService.GenerateInProcess(editing.Document!, config.GenModel, config.GenModelPath);
            Assert.True(run1.Succeeded);
            Assert.Equal(Path.GetFullPath(outputDir), run1.OutputDirectory);
            Assert.True(run1.CreatedCount > 0);
            Assert.Equal(0, run1.ModifiedCount);
            Assert.Equal(0, run1.UnchangedCount);
            Assert.Equal(0, run1.DeletedCount);

            // 2nd run without changes: all unchanged
            var run2 = genService.GenerateInProcess(editing.Document!, config.GenModel, config.GenModelPath);
            Assert.True(run2.Succeeded);
            Assert.Equal(0, run2.CreatedCount);
            Assert.Equal(0, run2.ModifiedCount);
            Assert.Equal(run1.WrittenFiles.Count, run2.UnchangedCount);
            Assert.Equal(0, run2.DeletedCount);

            // 3rd run after adding an attribute and deleting Objeto: reports modified + deleted orphan!
            editing.AddAttribute(heroId, "Vida", "dt_int32");
            editing.DeleteClass(itemId);
            var run3 = genService.GenerateInProcess(editing.Document!, config.GenModel, config.GenModelPath);
            Assert.True(run3.Succeeded);
            Assert.True(run3.ModifiedCount > 0);
            Assert.True(run3.DeletedCount > 0);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void GenerateInProcess_FrozenFixtureFrifloEcs_SucceedsAndBlocksWriteOnValidationErrors()
    {
        string tempDir = CreateTempDir();
        try
        {
            string modelPath = Path.Combine(tempDir, "inventory.model.json");
            File.Copy(FrozenFixturePath, modelPath);

            var editing = new ModelEditingService();
            editing.LoadFromFile(modelPath);

            var genService = new EditorGenerationService();
            string outputDir = Path.Combine(tempDir, "GeneratedEcs");
            var config = genService.CreateAndSaveGenModel(modelPath, outputDir, GenerationTarget.FrifloEcs, "Inventory");

            // Valid frozen fixture generates cleanly in-process.
            var okReport = genService.GenerateInProcess(editing.Document!, config.GenModel, config.GenModelPath);
            Assert.True(okReport.Succeeded, string.Join("\n", okReport.Validation.Items.Select(i => i.Diagnostic.Message)));
            Assert.True(okReport.CreatedCount > 0);

            // Introduce duplicate attribute name -> generation MUST block and return navigable error to cls_character.
            editing.AddAttribute("cls_character", "Level", "dt_int32");
            string blockedOutputDir = Path.Combine(tempDir, "ShouldNotExist");
            var blockedConfig = genService.CreateAndSaveGenModel(modelPath, blockedOutputDir, GenerationTarget.FrifloEcs, "Inventory");

            var failReport = genService.GenerateInProcess(editing.Document!, blockedConfig.GenModel, blockedConfig.GenModelPath);
            Assert.False(failReport.Succeeded);
            Assert.True(failReport.Validation.HasErrors);
            Assert.False(Directory.Exists(blockedOutputDir));
            Assert.Contains(failReport.Validation.Items, item => item.ClassId == "cls_character");
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void DiscoverGenModelsForModel_FindsSiblingDirectoryGenModelsPointingToSameModel()
    {
        string tempDir = CreateTempDir();
        try
        {
            string modelFolder = Path.Combine(tempDir, "Pilot");
            string ecsFolder = Path.Combine(tempDir, "Pilot.Ecs");
            string oopFolder = Path.Combine(tempDir, "Pilot.Oop");
            Directory.CreateDirectory(modelFolder);
            Directory.CreateDirectory(ecsFolder);
            Directory.CreateDirectory(oopFolder);

            string modelPath = Path.Combine(modelFolder, "game.model.json");
            File.Copy(FrozenFixturePath, modelPath);

            GenModelSerializer.SaveToFile(new GenModelDocument
            {
                ModelPath = "../Pilot/game.model.json",
                Target = GenerationTarget.FrifloEcs,
                RootNamespace = "Game.Ecs",
                OutputDirectory = "Generated"
            }, Path.Combine(ecsFolder, "game.genmodel.json"));

            GenModelSerializer.SaveToFile(new GenModelDocument
            {
                ModelPath = "../Pilot/game.model.json",
                Target = GenerationTarget.MinimalOop,
                RootNamespace = "Game.Oop",
                OutputDirectory = "Generated"
            }, Path.Combine(oopFolder, "game.genmodel.json"));

            var genService = new EditorGenerationService();
            var discovered = genService.DiscoverGenModelsForModel(modelPath);

            Assert.Equal(2, discovered.Count);
            Assert.Contains(discovered, d => d.GenModel.Target == GenerationTarget.FrifloEcs);
            Assert.Contains(discovered, d => d.GenModel.Target == GenerationTarget.MinimalOop);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    private static string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"godotdsl_stagec_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static void CleanupTempDir(string dir)
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
