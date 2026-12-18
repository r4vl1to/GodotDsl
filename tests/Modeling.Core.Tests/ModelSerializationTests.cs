using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Core.Validation;
using Xunit;

namespace Modeling.Core.Tests;

public class ModelSerializationTests
{
    public static string GetInventoryModelPath()
    {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"Could not locate frozen fixture at '{path}'.");
        }

        return path;
    }

    public static string GetLiveInventoryModelPath()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "samples", "Pilot.Inventory", "inventory.model.json");
            if (File.Exists(candidate))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new FileNotFoundException("Could not locate live samples/Pilot.Inventory/inventory.model.json.");
    }

    [Fact]
    public void InventoryModel_Roundtrip_PreservesSemanticJsonContent_IsDeterministic_AndUsesLf()
    {
        string path = GetInventoryModelPath();
        string originalText = File.ReadAllText(path, Encoding.UTF8);

        var loaded = ModelSerializer.LoadFromFile(path);
        var validation = new ModelValidator().Validate(loaded);

        Assert.True(validation.IsValid, string.Join("\n", validation.Diagnostics));
        Assert.Empty(validation.Warnings);

        // Verify key M2 elements loaded without loss from frozen v0 fixture.
        Assert.Equal(1, loaded.SchemaVersion);
        Assert.Equal("pkg_inventory", loaded.Package.Id);
        Assert.Equal(2, loaded.Package.DataTypes.Count);
        Assert.Equal(2, loaded.Package.Enums.Count);
        Assert.Equal(6, loaded.Package.Classes.Count);

        var questBound = loaded.Package.FindClass("cls_quest_bound");
        Assert.NotNull(questBound);
        Assert.True(questBound.IsMarker);
        Assert.Equal(["cls_character"], questBound.ApplicableToClassIds);

        var character = loaded.Package.FindClass("cls_character");
        Assert.NotNull(character);
        var equippedRef = Assert.Single(character.References, r => r.Id == "ref_character_equipped_items");
        Assert.NotNull(equippedRef.LinkAttributes);
        Assert.Single(equippedRef.LinkAttributes);
        Assert.Equal("lattr_equipped_slot", equippedRef.LinkAttributes[0].Id);
        Assert.Equal(["lattr_equipped_slot"], equippedRef.UniqueBy);
        Assert.Equal(DuplicateTargetPolicy.RejectIfLinkAttributesDiffer, equippedRef.DuplicateTargetPolicy);

        var equipClass = loaded.Package.FindClass("cls_equipment");
        Assert.NotNull(equipClass);
        var slotAttr = Assert.Single(equipClass.Attributes, a => a.Id == "attr_equip_slot");
        Assert.Equal(ModelValue.FromString("en_slot_main_hand"), slotAttr.DefaultValue);

        var stacks = Assert.Single(character.ValueRelations);
        Assert.Equal("attr_stack_item_code", stacks.KeyAttributeId);

        // Serialize once and verify LF-only and semantic JSON equivalence with original file.
        string serialized1 = ModelSerializer.Serialize(loaded);
        Assert.DoesNotContain("\r", serialized1);
        Assert.EndsWith("\n", serialized1);

        var originalNode = JsonNode.Parse(originalText);
        var serializedNode = JsonNode.Parse(serialized1);
        Assert.True(JsonNode.DeepEquals(originalNode, serializedNode), "Roundtrip JSON differs semantically from inventory.model.json.");

        // Second roundtrip must be byte-for-byte identical (deterministic).
        var reloaded = ModelSerializer.Deserialize(serialized1);
        string serialized2 = ModelSerializer.Serialize(reloaded);
        Assert.Equal(serialized1, serialized2);
    }

    [Fact]
    public void LiveInventoryModel_LoadsValidatesAndRoundtripsDeterministically()
    {
        string path = GetLiveInventoryModelPath();
        string originalText = File.ReadAllText(path, Encoding.UTF8);

        var loaded = ModelSerializer.LoadFromFile(path);
        var validation = new ModelValidator().Validate(loaded);

        Assert.True(validation.IsValid, string.Join("\n", validation.Diagnostics));
        Assert.Empty(validation.Warnings);

        string serialized = ModelSerializer.Serialize(loaded);
        Assert.DoesNotContain("\r", serialized);
        Assert.EndsWith("\n", serialized);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(originalText), JsonNode.Parse(serialized)));
    }

    [Fact]
    public void SaveToFile_AndLoadFromFile_WriteUtf8WithoutBomAndLfLineEndings()
    {
        var loaded = ModelSerializer.LoadFromFile(GetInventoryModelPath());
        string tempPath = Path.Combine(Path.GetTempPath(), $"godotdsl-roundtrip-{Guid.NewGuid():N}.model.json");

        try
        {
            ModelSerializer.SaveToFile(loaded, tempPath);
            byte[] bytes = File.ReadAllBytes(tempPath);

            // UTF-8 without BOM
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
            // No CR characters
            Assert.DoesNotContain((byte)'\r', bytes);
            Assert.Equal((byte)'\n', bytes[^1]);

            var reloaded = ModelSerializer.LoadFromFile(tempPath);
            Assert.Equal(ModelSerializer.Serialize(loaded), ModelSerializer.Serialize(reloaded));
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                File.Delete(tempPath);
            }
        }
    }

    [Fact]
    public void Deserialize_RejectsUnknownJsonProperty_ToPreventSilentLoss()
    {
        const string jsonWithUnknownField = """
        {
          "schemaVersion": 1,
          "unexpectedRootField": true,
          "package": {
            "id": "pkg_test",
            "name": "Test",
            "dataTypes": [],
            "enums": [],
            "classes": []
          }
        }
        """;

        Assert.Throws<JsonException>(() => ModelSerializer.Deserialize(jsonWithUnknownField));
    }

    [Fact]
    public void Deserialize_RejectsNonPrimitiveDefaultValue()
    {
        const string jsonWithArrayDefault = """
        {
          "schemaVersion": 1,
          "package": {
            "id": "pkg_test",
            "name": "Test",
            "dataTypes": [
              { "id": "dt_string", "name": "String", "primitiveKind": "String" }
            ],
            "enums": [],
            "classes": [
              {
                "id": "cls_a",
                "name": "A",
                "isAbstract": false,
                "isMarker": false,
                "tagSerializationKey": "t.a",
                "componentGroups": [
                  { "id": "grp_a", "name": "AData", "serializationKey": "c.a" }
                ],
                "attributes": [
                  {
                    "id": "attr_a",
                    "name": "Tags",
                    "typeId": "dt_string",
                    "isNullable": false,
                    "defaultValue": ["a", "b"],
                    "componentGroupId": "grp_a",
                    "serializationKey": "tags"
                  }
                ],
                "references": [],
                "valueRelations": []
              }
            ]
          }
        }
        """;

        Assert.Throws<JsonException>(() => ModelSerializer.Deserialize(jsonWithArrayDefault));
    }
}
