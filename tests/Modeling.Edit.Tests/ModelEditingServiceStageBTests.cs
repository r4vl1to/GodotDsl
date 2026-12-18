using System.Text.Json.Nodes;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Core.Validation;
using Modeling.Edit.Editing;
using Modeling.Edit.Layout;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class ModelEditingServiceStageBTests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    [Fact]
    public void LoadAndSaveWithoutChanges_ProducesSemanticallyEquivalentJson_WithBackupAndLayout()
    {
        string tempDir = CreateTempDir();
        try
        {
            string modelPath = Path.Combine(tempDir, "inventory.model.json");
            File.Copy(FrozenFixturePath, modelPath);
            string originalRaw = File.ReadAllText(modelPath);

            var service = new ModelEditingService();
            service.LoadFromFile(modelPath);
            var saveResult = service.Save();

            // .bak created for existing model file and matches original content.
            Assert.NotNull(saveResult.ModelBackupPath);
            Assert.True(File.Exists(saveResult.ModelBackupPath));
            Assert.Equal(originalRaw, File.ReadAllText(saveResult.ModelBackupPath!));
            Assert.Null(saveResult.LayoutBackupPath);

            // Sibling layout file created with schemaVersion = 1.
            Assert.True(File.Exists(saveResult.LayoutPath));
            var savedLayout = LayoutSerializer.LoadFromFile(saveResult.LayoutPath);
            Assert.Equal(DiagramLayout.CurrentSchemaVersion, savedLayout.SchemaVersion);
            Assert.Equal(6, savedLayout.Nodes.Count);

            // Saved model JSON is semantically equivalent (Enum, ValueRelations, LinkAttributes, UniqueBy, Opposite intact).
            string savedRaw = File.ReadAllText(modelPath);
            var originalJson = JsonNode.Parse(originalRaw);
            var savedJson = JsonNode.Parse(savedRaw);
            Assert.True(JsonNode.DeepEquals(originalJson, savedJson), "Saved JSON diverged semantically from original.");

            var reloaded = ModelSerializer.LoadFromFile(modelPath);
            Assert.Equal(2, reloaded.Package.Enums.Count);
            Assert.Contains(reloaded.Package.Enums, e => e.Members.Any(m => m.Aliases is { Count: > 0 }));

            var character = reloaded.Package.FindClass("cls_character")!;
            Assert.Single(character.ValueRelations);
            var equippedRef = character.References.Single(r => r.Id == "ref_character_equipped_items");
            Assert.NotNull(equippedRef.LinkAttributes);
            Assert.Single(equippedRef.LinkAttributes!);
            Assert.Equal(["lattr_equipped_slot"], equippedRef.UniqueBy);
            Assert.Equal(DuplicateTargetPolicy.RejectIfLinkAttributesDiffer, equippedRef.DuplicateTargetPolicy);

            var guildRef = character.References.Single(r => r.Id == "ref_character_guild");
            Assert.Equal("ref_guild_members", guildRef.OppositeReferenceId);
            Assert.Equal(OppositeConflictPolicy.NotApplicable, guildRef.OppositeConflictPolicy);

            AssertModelValid(reloaded);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void SetClassPosition_AndSecondSave_PersistsLayoutAndCreatesLayoutBackup()
    {
        string tempDir = CreateTempDir();
        try
        {
            string modelPath = Path.Combine(tempDir, "inventory.model.json");
            File.Copy(FrozenFixturePath, modelPath);

            var service = new ModelEditingService();
            service.LoadFromFile(modelPath);
            var firstSave = service.Save();
            string firstLayoutRaw = File.ReadAllText(firstSave.LayoutPath);

            int changedEvents = 0;
            int dirtyEvents = 0;
            service.Changed += () => changedEvents++;
            service.DirtyStateChanged += () => dirtyEvents++;

            service.SetClassPosition("cls_character", 612.4f, 345.8f);
            Assert.True(service.IsDirty);
            Assert.Equal(0, changedEvents); // Dragging position does not force full GraphNode rebuild.
            Assert.Equal(1, dirtyEvents);

            var secondSave = service.Save();
            Assert.False(service.IsDirty);
            Assert.NotNull(secondSave.LayoutBackupPath);
            Assert.True(File.Exists(secondSave.LayoutBackupPath));
            Assert.Equal(firstLayoutRaw, File.ReadAllText(secondSave.LayoutBackupPath!));

            var reloadedService = new ModelEditingService();
            reloadedService.LoadFromFile(modelPath);
            var charNode = reloadedService.BuildDiagramProjection().Nodes.Single(n => n.ClassId == "cls_character");
            Assert.Equal(new NodePosition(612f, 346f), charNode.Position);
        }
        finally
        {
            CleanupTempDir(tempDir);
        }
    }

    [Fact]
    public void AddRenameAndDeleteClass_GeneratesDefaults_WarnsAboutManualCode_AndKeepsModelValid()
    {
        var service = LoadFrozenInMemory();

        // Add class inheriting NamedEntity
        var addResult = service.AddClass("Pet", baseClassId: "cls_named_entity");
        Assert.NotNull(addResult.ElementId);
        var pet = service.GetClass(addResult.ElementId!)!;
        Assert.Equal("Pet", pet.Name);
        Assert.StartsWith("cls_", pet.Id);
        Assert.Equal("cls_named_entity", pet.BaseClassId);
        Assert.False(string.IsNullOrWhiteSpace(pet.TagSerializationKey));
        Assert.True(service.Layout!.Nodes.ContainsKey(pet.Id));
        AssertModelValid(service.Document!);

        // Rename preserves Id and TagSerializationKey and warns about Manual/
        string originalId = pet.Id;
        string? originalTagKey = pet.TagSerializationKey;
        var renameResult = service.RenameClass(pet.Id, "Companion");
        Assert.Equal(originalId, pet.Id);
        Assert.Equal(originalTagKey, pet.TagSerializationKey);
        Assert.Equal("Companion", pet.Name);
        Assert.NotNull(renameResult.ManualCodeWarning);
        Assert.Contains("al generar", renameResult.ManualCodeWarning);
        AssertModelValid(service.Document!);

        // Delete Item: check impact and cascade cleanup (Equipment base, Character backpack/bank refs, layout)
        var impact = service.GetDeleteClassImpact("cls_item");
        Assert.Equal("Item", impact.ElementName);
        Assert.Equal(1, impact.AffectedSubclasses);
        Assert.Equal(2, impact.AffectedIncomingReferences);

        var deleteResult = service.DeleteClass("cls_item");
        Assert.NotNull(deleteResult.ManualCodeWarning);
        Assert.Contains("al generar", deleteResult.ManualCodeWarning);
        Assert.Null(service.GetClass("cls_item"));
        Assert.False(service.Layout.Nodes.ContainsKey("cls_item"));
        Assert.Null(service.GetClass("cls_equipment")!.BaseClassId);
        var charRefs = service.GetClass("cls_character")!.References;
        Assert.DoesNotContain(charRefs, r => r.TargetClassId == "cls_item");
        AssertModelValid(service.Document!);
    }

    [Fact]
    public void SetClassBaseClass_RejectsSelfInheritanceMarkerBaseAndCycles()
    {
        var service = LoadFrozenInMemory();

        Assert.Throws<InvalidOperationException>(() => service.SetClassBaseClass("cls_item", "cls_item"));
        Assert.Throws<InvalidOperationException>(() => service.SetClassBaseClass("cls_item", "cls_quest_bound"));
        Assert.Throws<InvalidOperationException>(() => service.SetClassBaseClass("cls_item", "cls_equipment"));
    }

    [Fact]
    public void AddRenameUpdateDeleteAttribute_AutoCreatesGroup_PreservesKeyOnRename_AndCleansLinkAttributeSource()
    {
        var service = LoadFrozenInMemory();

        var petId = service.AddClass("Pet").ElementId!;
        var attrResult = service.AddAttribute(petId, "Age", "dt_int32");
        var pet = service.GetClass(petId)!;
        var ageAttr = pet.Attributes.Single(a => a.Id == attrResult.ElementId);

        Assert.Single(pet.ComponentGroups);
        Assert.Equal(pet.ComponentGroups[0].Id, ageAttr.ComponentGroupId);
        Assert.Equal("age", ageAttr.SerializationKey);
        Assert.Equal(ModelValue.FromInteger(0), ageAttr.DefaultValue);
        AssertModelValid(service.Document!);

        // Rename preserves serializationKey and warns about Manual/
        var renameResult = service.RenameAttribute(petId, ageAttr.Id, "Years");
        Assert.Equal("Years", ageAttr.Name);
        Assert.Equal("age", ageAttr.SerializationKey);
        Assert.NotNull(renameResult.ManualCodeWarning);
        Assert.Contains("al generar", renameResult.ManualCodeWarning);
        AssertModelValid(service.Document!);

        // Update type to enum
        service.UpdateAttribute(petId, ageAttr.Id, "enum_item_rarity", isNullable: false, ModelValue.FromString("en_rarity_rare"));
        Assert.Equal("enum_item_rarity", ageAttr.TypeId);
        Assert.Equal(ModelValue.FromString("en_rarity_rare"), ageAttr.DefaultValue);
        AssertModelValid(service.Document!);

        // Deleting Equipment.Slot clears EquippedItems.Slot's SourceTargetAttributeId so validation remains valid.
        var deleteResult = service.DeleteAttribute("cls_equipment", "attr_equip_slot");
        Assert.NotNull(deleteResult.ManualCodeWarning);
        Assert.Contains("al generar", deleteResult.ManualCodeWarning);

        var equippedRef = service.GetClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        Assert.Null(equippedRef.LinkAttributes![0].SourceTargetAttributeId);
        AssertModelValid(service.Document!);
    }

    [Fact]
    public void AddRenameUpdateDeleteReference_AppliesReasonableDefaults_AndCleansDerivedOpposite()
    {
        var service = LoadFrozenInMemory();

        var petId = service.AddClass("Pet", baseClassId: "cls_named_entity").ElementId!;
        var refResult = service.AddReference(petId, "Owner", "cls_character");
        var pet = service.GetClass(petId)!;
        var ownerRef = pet.References.Single(r => r.Id == refResult.ElementId);

        Assert.Equal(ReferenceCardinality.ZeroOrOne, ownerRef.Cardinality);
        Assert.True(ownerRef.IsUnique);
        Assert.False(ownerRef.IsOrdered);
        Assert.Equal(DeletePolicy.Orphan, ownerRef.DeletePolicy);
        Assert.Equal(ReassignPolicy.Replace, ownerRef.ReassignPolicy);
        Assert.False(string.IsNullOrWhiteSpace(ownerRef.SerializationKey));
        Assert.False(string.IsNullOrWhiteSpace(ownerRef.TargetFieldSerializationKey));
        AssertModelValid(service.Document!);

        // Toggle containment on -> Cascade + containment tag, no component serialization key.
        service.UpdateReference(petId, ownerRef.Id, "cls_item", ReferenceCardinality.ZeroOrMany, isContainment: true);
        Assert.True(ownerRef.IsContainment);
        Assert.Equal(DeletePolicy.Cascade, ownerRef.DeletePolicy);
        Assert.Null(ownerRef.ReassignPolicy);
        Assert.Null(ownerRef.SerializationKey);
        Assert.False(string.IsNullOrWhiteSpace(ownerRef.ContainmentTagName));
        Assert.False(string.IsNullOrWhiteSpace(ownerRef.ContainmentTagSerializationKey));
        AssertModelValid(service.Document!);

        // Toggle containment off -> Orphan + component serialization keys restored.
        service.UpdateReference(petId, ownerRef.Id, "cls_item", ReferenceCardinality.ZeroOrOne, isContainment: false);
        Assert.False(ownerRef.IsContainment);
        Assert.Equal(DeletePolicy.Orphan, ownerRef.DeletePolicy);
        Assert.Equal(ReassignPolicy.Replace, ownerRef.ReassignPolicy);
        Assert.Null(ownerRef.ContainmentTagName);
        Assert.False(string.IsNullOrWhiteSpace(ownerRef.SerializationKey));
        AssertModelValid(service.Document!);

        // Rename reference preserves keys and warns about Manual/.
        string? keyBeforeRename = ownerRef.SerializationKey;
        var renameResult = service.RenameReference(petId, ownerRef.Id, "FavoriteToy");
        Assert.Equal("FavoriteToy", ownerRef.Name);
        Assert.Equal(keyBeforeRename, ownerRef.SerializationKey);
        Assert.NotNull(renameResult.ManualCodeWarning);
        Assert.Contains("al generar", renameResult.ManualCodeWarning);
        AssertModelValid(service.Document!);

        // Deleting Character.Guild also removes its derived opposite Guild.Members so the model stays valid.
        var delOppResult = service.DeleteReference("cls_character", "ref_character_guild");
        Assert.NotNull(delOppResult.ManualCodeWarning);
        Assert.Contains("al generar", delOppResult.ManualCodeWarning);
        Assert.DoesNotContain(service.GetClass("cls_guild")!.References, r => r.Id == "ref_guild_members");
        AssertModelValid(service.Document!);
    }

    [Fact]
    public void TryParseDefaultValue_HandlesPrimitivesAndEnums_AndRejectsInvalidInput()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);

        Assert.True(ModelDefaults.TryParseDefaultValue(doc.Package, "dt_int32", false, "42", out var intVal, out _));
        Assert.Equal(ModelValue.FromInteger(42), intVal);

        Assert.False(ModelDefaults.TryParseDefaultValue(doc.Package, "dt_int32", false, "abc", out _, out var err));
        Assert.NotNull(err);

        Assert.True(ModelDefaults.TryParseDefaultValue(doc.Package, "enum_item_rarity", false, "Epic", out var enumVal, out _));
        Assert.Equal(ModelValue.FromString("en_rarity_epic"), enumVal);

        Assert.True(ModelDefaults.TryParseDefaultValue(doc.Package, "dt_string", true, "", out var nullVal, out _));
        Assert.Null(nullVal);
    }

    private static ModelEditingService LoadFrozenInMemory()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var service = new ModelEditingService();
        service.LoadDocument(doc);
        return service;
    }

    private static void AssertModelValid(ModelDocument document)
    {
        var result = new ModelValidator().Validate(document);
        var errors = result.Errors.Select(e => $"{e.Code}: {e.Message}").ToList();
        Assert.True(result.IsValid, $"Expected valid model, got errors:\n{string.Join("\n", errors)}");
    }

    private static string CreateTempDir()
    {
        string dir = Path.Combine(Path.GetTempPath(), $"godotdsl_stageb_{Guid.NewGuid():N}");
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
