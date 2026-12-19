using System.Text.Json.Nodes;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Core.Validation;
using Modeling.Edit.Layout;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class UndoRedoTests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    [Fact]
    public void EverySingleOperation_UndoRestoresIdenticalModelAndLayout_AndRedoReproducesResult()
    {
        var service = LoadFrozenService();

        // 1. AddClass
        string addedClassId = string.Empty;
        AssertUndoRedoRoundtrip(service, () =>
        {
            addedClassId = service.AddClass("Pet", baseClassId: "cls_named_entity").ElementId!;
        });

        // 2. RenameClass
        AssertUndoRedoRoundtrip(service, () => service.RenameClass(addedClassId, "Companion"));

        // 3. SetClassBaseClass
        AssertUndoRedoRoundtrip(service, () => service.SetClassBaseClass(addedClassId, "cls_item"));
        AssertUndoRedoRoundtrip(service, () => service.SetClassBaseClass(addedClassId, null));

        // 4. SetClassAbstract
        AssertUndoRedoRoundtrip(service, () => service.SetClassAbstract(addedClassId, true));
        AssertUndoRedoRoundtrip(service, () => service.SetClassAbstract(addedClassId, false));

        // 5. AddAttribute on new class (also auto-creates ComponentGroup; Undo must remove both!)
        string addedAttrId = string.Empty;
        AssertUndoRedoRoundtrip(service, () =>
        {
            addedAttrId = service.AddAttribute(addedClassId, "Loyalty", "dt_int32").ElementId!;
        });

        // 6. RenameAttribute
        AssertUndoRedoRoundtrip(service, () => service.RenameAttribute(addedClassId, addedAttrId, "Bond"));

        // 7. UpdateAttribute
        AssertUndoRedoRoundtrip(service, () =>
            service.UpdateAttribute(addedClassId, addedAttrId, "enum_item_rarity", isNullable: true, defaultValue: ModelValue.FromString("en_rarity_epic")));

        // 8. AddReference
        string addedRefId = string.Empty;
        AssertUndoRedoRoundtrip(service, () =>
        {
            addedRefId = service.AddReference(addedClassId, "Owner", "cls_character", ReferenceCardinality.ZeroOrOne, isContainment: false).ElementId!;
        });

        // 9. RenameReference
        AssertUndoRedoRoundtrip(service, () => service.RenameReference(addedClassId, addedRefId, "Master"));

        // 10. UpdateReference (containment on + cardinality change, then off)
        AssertUndoRedoRoundtrip(service, () =>
            service.UpdateReference(addedClassId, addedRefId, "cls_item", ReferenceCardinality.ZeroOrMany, isContainment: true));
        AssertUndoRedoRoundtrip(service, () =>
            service.UpdateReference(addedClassId, addedRefId, "cls_character", ReferenceCardinality.ZeroOrOne, isContainment: false));

        // 11. DeleteReference (including deleting Character.Guild which cleans derived opposite Guild.Members)
        AssertUndoRedoRoundtrip(service, () => service.DeleteReference(addedClassId, addedRefId));
        AssertUndoRedoRoundtrip(service, () => service.DeleteReference("cls_character", "ref_character_guild"));

        // 12. DeleteAttribute (including Equipment.Slot which is referenced by EquippedItems.Slot.SourceTargetAttributeId)
        AssertUndoRedoRoundtrip(service, () => service.DeleteAttribute(addedClassId, addedAttrId));
        AssertUndoRedoRoundtrip(service, () => service.DeleteAttribute("cls_equipment", "attr_equip_slot"));

        // 13. DeleteClass (simple class)
        AssertUndoRedoRoundtrip(service, () => service.DeleteClass(addedClassId));

        // 14. Move single class & RecomputeAutoLayout
        AssertUndoRedoRoundtrip(service, () => service.SetClassPosition("cls_character", 900f, 450f, mergeWithPrevious: false));
        AssertUndoRedoRoundtrip(service, () => service.RecomputeAutoLayout());
    }

    [Fact]
    public void DeleteClassWithSubclassesIncomingReferencesOppositesAndMarkers_UndoRestoresEverythingAtomicallyWithZeroOrphans()
    {
        var service = LoadFrozenService();

        // Add a subclass of Character AND an incoming reference to Character so Character has:
        // - a subclass (EliteCharacter -> Character)
        // - incoming reference + derived opposite (Guild.Members <-> Character.Guild)
        // - marker applicability (QuestBound -> Character)
        // - saved layout position
        var subId = service.AddClass("EliteCharacter", baseClassId: "cls_character").ElementId!;
        var questId = service.AddClass("Quest", baseClassId: "cls_named_entity").ElementId!;
        service.AddReference(questId, "Owner", "cls_character", ReferenceCardinality.ZeroOrOne, isContainment: false);
        service.SetClassPosition("cls_character", 512f, 384f, mergeWithPrevious: false);

        var before = CaptureSnapshot(service);
        AssertModelValid(service.Document!);

        // Delete Character atomically.
        service.DeleteClass("cls_character");
        Assert.Equal("Borrar clase 'Character'", service.NextUndoDescription);
        Assert.Null(service.GetClass("cls_character"));
        Assert.False(service.Layout!.Nodes.ContainsKey("cls_character"));
        Assert.Null(service.GetClass(subId)!.BaseClassId);
        Assert.DoesNotContain(service.GetClass("cls_guild")!.References, r => r.Id == "ref_guild_members");
        Assert.DoesNotContain(service.GetClass(questId)!.References, r => r.TargetClassId == "cls_character");
        Assert.DoesNotContain("cls_character", service.GetClass("cls_quest_bound")!.ApplicableToClassIds!);
        AssertNoLayoutOrphans(service);
        AssertModelValid(service.Document!);

        var afterDelete = CaptureSnapshot(service);

        // Undo in ONE atomic step: model + layout MUST be semantically identical to before delete!
        service.Undo();
        var afterUndo = CaptureSnapshot(service);
        AssertSnapshotsSemanticallyEqual(before, afterUndo);
        Assert.Equal(new NodePosition(512f, 384f), service.Layout.Nodes["cls_character"]);
        Assert.Equal("cls_character", service.GetClass(subId)!.BaseClassId);
        Assert.Contains(service.GetClass("cls_guild")!.References, r => r.Id == "ref_guild_members" && r.OppositeReferenceId == "ref_character_guild");
        Assert.Contains("cls_character", service.GetClass("cls_quest_bound")!.ApplicableToClassIds!);
        AssertNoLayoutOrphans(service);
        AssertModelValid(service.Document!);

        // Redo in ONE atomic step: reproduces the deleted state cleanly with zero orphans!
        service.Redo();
        var afterRedo = CaptureSnapshot(service);
        AssertSnapshotsSemanticallyEqual(afterDelete, afterRedo);
        AssertNoLayoutOrphans(service);
        AssertModelValid(service.Document!);
    }

    [Fact]
    public void ContinuousDragMove_CoalescesIntoSingleUndoStep_AndMultiNodeMoveIsAtomic()
    {
        var service = LoadFrozenService();
        var startPos = service.Layout!.Nodes["cls_character"];

        // Continuous SetClassPosition calls (simulating dragging one box) merge into 1 undo step.
        service.SetClassPosition("cls_character", startPos.X + 20f, startPos.Y + 10f, mergeWithPrevious: true);
        service.SetClassPosition("cls_character", startPos.X + 60f, startPos.Y + 35f, mergeWithPrevious: true);
        service.SetClassPosition("cls_character", startPos.X + 120f, startPos.Y + 80f, mergeWithPrevious: true);

        Assert.True(service.CanUndo);
        Assert.Equal("Mover clase 'Character'", service.NextUndoDescription);

        // ONE undo restores exact original position and clears dirty flag.
        service.Undo();
        Assert.Equal(startPos, service.Layout.Nodes["cls_character"]);
        Assert.False(service.CanUndo);
        Assert.False(service.IsDirty);

        // Multi-node MoveClasses records a single atomic step.
        var guildStart = service.Layout.Nodes["cls_guild"];
        var itemStart = service.Layout.Nodes["cls_item"];
        service.MoveClasses(new Dictionary<string, NodePosition>
        {
            ["cls_guild"] = new NodePosition(guildStart.X + 100f, guildStart.Y + 50f),
            ["cls_item"] = new NodePosition(itemStart.X + 100f, itemStart.Y + 50f)
        });

        Assert.Equal("Mover 2 clases", service.NextUndoDescription);
        service.Undo();
        Assert.Equal(guildStart, service.Layout.Nodes["cls_guild"]);
        Assert.Equal(itemStart, service.Layout.Nodes["cls_item"]);
        Assert.False(service.IsDirty);
    }

    [Fact]
    public void IsDirty_TracksSavePointAccuratelyAcrossUndoRedoSaveAndBranching()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_undodirty_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            string modelPath = Path.Combine(tempDir, "inventory.model.json");
            File.Copy(FrozenFixturePath, modelPath);

            var service = new ModelEditingService();
            service.LoadFromFile(modelPath);
            Assert.False(service.IsDirty);

            // Edit -> dirty; Undo back to initial loaded state -> clean!
            service.RenameClass("cls_guild", "Clan");
            Assert.True(service.IsDirty);
            service.Undo();
            Assert.False(service.IsDirty);

            // Redo -> dirty; Save -> clean!
            service.Redo();
            Assert.True(service.IsDirty);
            service.Save();
            Assert.False(service.IsDirty);

            // Undo past saved state -> dirty again; Redo back to saved state -> clean again!
            service.Undo();
            Assert.True(service.IsDirty);
            service.Redo();
            Assert.False(service.IsDirty);

            // Undo past saved state, then perform a different edit -> clears Redo and stays dirty.
            service.Undo();
            service.RenameClass("cls_item", "Relic");
            Assert.False(service.CanRedo);
            Assert.True(service.IsDirty);
            service.Undo();
            // Now at version 0 while disk has saved version 1 -> still dirty!
            Assert.True(service.IsDirty);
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
    public void LoadingAnotherModelOrCreatingNew_ClearsUndoRedoHistory()
    {
        var service = LoadFrozenService();
        service.RenameClass("cls_guild", "Clan");
        Assert.True(service.CanUndo);

        // Creating a new model clears history.
        service.CreateNew("OtroJuego");
        Assert.False(service.CanUndo);
        Assert.False(service.CanRedo);
        Assert.Null(service.NextUndoDescription);
        Assert.Null(service.NextRedoDescription);

        // Make an edit, then load another model -> history clears again.
        service.AddClass("Heroe");
        Assert.True(service.CanUndo);

        service.LoadDocument(ModelSerializer.LoadFromFile(FrozenFixturePath));
        Assert.False(service.CanUndo);
        Assert.False(service.CanRedo);
        Assert.False(service.IsDirty);
    }

    private sealed record StateSnapshot(string ModelJson, string LayoutJson);

    private static StateSnapshot CaptureSnapshot(ModelEditingService service) => new(
        ModelSerializer.Serialize(service.Document!),
        LayoutSerializer.Serialize(service.Layout!));

    private static void AssertSnapshotsSemanticallyEqual(StateSnapshot expected, StateSnapshot actual)
    {
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected.ModelJson), JsonNode.Parse(actual.ModelJson)),
            "Model JSON diverged semantically after Undo/Redo.");
        Assert.True(
            JsonNode.DeepEquals(JsonNode.Parse(expected.LayoutJson), JsonNode.Parse(actual.LayoutJson)),
            "Layout JSON diverged semantically after Undo/Redo.");
    }

    private static void AssertUndoRedoRoundtrip(ModelEditingService service, Action operation)
    {
        var before = CaptureSnapshot(service);
        operation();
        var after = CaptureSnapshot(service);

        Assert.True(service.CanUndo);
        Assert.False(string.IsNullOrWhiteSpace(service.NextUndoDescription));
        Assert.False(
            JsonNode.DeepEquals(JsonNode.Parse(before.ModelJson), JsonNode.Parse(after.ModelJson)) &&
            JsonNode.DeepEquals(JsonNode.Parse(before.LayoutJson), JsonNode.Parse(after.LayoutJson)),
            "Expected operation to modify model or layout.");

        service.Undo();
        var afterUndo = CaptureSnapshot(service);
        AssertSnapshotsSemanticallyEqual(before, afterUndo);
        AssertNoLayoutOrphans(service);
        AssertModelValid(service.Document!);

        Assert.True(service.CanRedo);
        Assert.False(string.IsNullOrWhiteSpace(service.NextRedoDescription));

        service.Redo();
        var afterRedo = CaptureSnapshot(service);
        AssertSnapshotsSemanticallyEqual(after, afterRedo);
        AssertNoLayoutOrphans(service);
        AssertModelValid(service.Document!);
    }

    private static void AssertNoLayoutOrphans(ModelEditingService service)
    {
        var classIds = service.Document!.Package.Classes.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var layoutClassId in service.Layout!.Nodes.Keys)
        {
            Assert.Contains(layoutClassId, classIds);
        }
    }

    private static void AssertModelValid(ModelDocument document)
    {
        var result = new ModelValidator().Validate(document);
        var errors = result.Errors.Select(e => $"{e.Code}: {e.Message}").ToList();
        Assert.True(result.IsValid, $"Expected valid model, got errors:\n{string.Join("\n", errors)}");
    }

    private static ModelEditingService LoadFrozenService()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var service = new ModelEditingService();
        service.LoadDocument(doc);
        return service;
    }
}
