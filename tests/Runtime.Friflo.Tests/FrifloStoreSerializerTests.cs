using System.Text;
using Friflo.Engine.ECS;
using Pilot.Inventory.Generated;
using Pilot.Inventory.Manual;
using Runtime.Friflo.Serialization;
using Xunit;

namespace Runtime.Friflo.Tests;

public enum RenamedEquipmentSlotV2
{
    Head = 0,
    Chest = 1,
    PrimaryHand = 2,
    SecondaryHand = 3,
    Ring = 4
}

public struct RenamedSlotHolder : IComponent
{
    public RenamedEquipmentSlotV2 ActiveSlot;
}

public struct RarityCountRelation : IRelation<ItemRarity>
{
    public ItemRarity Rarity;
    public int Count;
    public ItemRarity GetRelationKey() => Rarity;
}

public struct UnregisteredProbeComponent : IComponent
{
    public int Value;
}

public struct UnregisteredProbeTag : ITag { }

public struct AllPrimitivesProbe : IComponent
{
    public string? Note;
    public long BigId;
    public byte Flags;
    public float Ratio;
    public double Precise;
    public decimal Price;
    public bool Active;
    public Guid CorrelationId;
    public EquipmentSlot? OptionalSlot;
}

public class FrifloStoreSerializerTests
{
    private static string GetPilotSaveV0Path() =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "pilot-save-v0.json");

    [Fact]
    public void ReadIntoStore_LoadsFrozenPilotSaveV0_RestoringAllRelationsChildrenTagsAndEnums()
    {
        string fixturePath = GetPilotSaveV0Path();
        Assert.True(File.Exists(fixturePath), $"No se encontró el fixture en {fixturePath}");

        var serializer = PilotInventorySerialization.CreateSerializer();
        var store = new EntityStore();

        using (var fs = File.OpenRead(fixturePath))
        {
            serializer.ReadIntoStore(store, fs);
        }

        Assert.Equal(8, store.Count);

        var guild = store.GetEntityById(1);
        var hero = store.GetEntityById(2);
        var ally = store.GetEntityById(3);
        var torch = store.GetEntityById(4);
        var sword = store.GetEntityById(5);
        var shield = store.GetEntityById(6);
        var ingot = store.GetEntityById(7);
        var relic = store.GetEntityById(8);

        Assert.True(guild.Tags.Has<GuildTag>());
        Assert.Equal("g_rangers", guild.GetComponent<IdentityData>().Code);
        Assert.Equal(50, guild.GetComponent<GuildInfo>().MaxMembers);

        Assert.True(hero.Tags.Has<CharacterTag>());
        Assert.True(hero.Tags.Has<QuestBoundTag>());
        Assert.Equal("c_aria", hero.GetComponent<IdentityData>().Code);
        Assert.Equal(5, hero.GetComponent<CharacterStats>().Level);
        Assert.Equal(275, hero.GetComponent<CharacterStats>().Gold);
        Assert.Equal(guild, hero.GetComponent<GuildMemberLink>().Guild);

        // Contención diferenciada y forward references en children [4, 5, 6, 7]
        Assert.Equal(4, hero.ChildEntities.Count);
        Assert.Equal(3, InventoryFactory.GetBackpackItems(hero).Count);
        Assert.Single(InventoryFactory.GetBankItems(hero));
        Assert.Equal(hero, torch.Parent);
        Assert.Equal(hero, sword.Parent);
        Assert.Equal(hero, shield.Parent);
        Assert.Equal(hero, ingot.Parent);
        Assert.Equal(ally, relic.Parent);

        // Ambas relaciones restauradas simultáneamente en hero (supera el bug de EntitySerializer 3.6.0)
        var heroEquipped = hero.GetRelations<EquippedItemLink>();
        Assert.Equal(2, heroEquipped.Length);
        Assert.True(hero.TryGetRelation<EquippedItemLink, Entity>(sword, out var swordLink));
        Assert.Equal(EquipmentSlot.MainHand, swordLink.Slot);
        Assert.True(hero.TryGetRelation<EquippedItemLink, Entity>(shield, out var shieldLink));
        Assert.Equal(EquipmentSlot.OffHand, shieldLink.Slot);

        var heroStacks = hero.GetRelations<InventoryStackRelation>();
        Assert.Equal(2, heroStacks.Length);
        Assert.True(hero.TryGetRelation<InventoryStackRelation, string>("potion_small", out var heroPotions));
        Assert.Equal(2, heroPotions.Quantity);
        Assert.True(hero.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out var heroArrows));
        Assert.Equal(20, heroArrows.Quantity);

        // Ally y enums restaurados vía aliases de v0
        Assert.Equal(guild, ally.GetComponent<GuildMemberLink>().Guild);
        Assert.True(ally.TryGetRelation<InventoryStackRelation, string>("potion_small", out var allyPotions));
        Assert.Equal(2, allyPotions.Quantity);
        Assert.True(ally.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out var allyArrows));
        Assert.Equal(12, allyArrows.Quantity);
        Assert.Equal(ItemRarity.Epic, relic.GetComponent<ItemData>().Rarity);
        Assert.Equal(ItemRarity.Rare, sword.GetComponent<ItemData>().Rarity);
        Assert.Equal(EquipmentSlot.MainHand, sword.GetComponent<EquipmentStats>().Slot);
        Assert.Equal(EquipmentSlot.OffHand, shield.GetComponent<EquipmentStats>().Slot);

        // Lógica manual sobre los datos restaurados
        Assert.Equal(19, InventoryLogic.CalculateTotalAttack(hero));
        Assert.Equal(16, InventoryLogic.CalculateCarriedWeight(hero));
        Assert.Equal(25, InventoryLogic.CalculateBankWeight(hero));
        Assert.Equal(2, IndexExtensions.GetIncomingLinks<GuildMemberLink>(guild).Count);
    }

    [Fact]
    public void WriteToString_EmitsCanonicalEnumSerializationKeys_IsDeterministic_AndRoundtrips()
    {
        var serializer = PilotInventorySerialization.CreateSerializer();
        var loaded = new EntityStore();
        using (var fs = File.OpenRead(GetPilotSaveV0Path()))
        {
            serializer.ReadIntoStore(loaded, fs);
        }

        string json1 = serializer.WriteToString(loaded);
        string json2 = serializer.WriteToString(loaded);

        Assert.Equal(json1, json2);
        Assert.DoesNotContain("\r", json1);
        Assert.EndsWith("\n", json1);

        // Emite serializationKey canónica de enums (no el nombre C# de v0)
        Assert.Contains("\"slot\": \"main_hand\"", json1);
        Assert.Contains("\"slot\": \"off_hand\"", json1);
        Assert.Contains("\"rarity\": \"common\"", json1);
        Assert.Contains("\"rarity\": \"uncommon\"", json1);
        Assert.Contains("\"rarity\": \"rare\"", json1);
        Assert.Contains("\"rarity\": \"epic\"", json1);
        Assert.DoesNotContain("\"MainHand\"", json1);
        Assert.DoesNotContain("\"OffHand\"", json1);
        Assert.DoesNotContain("\"Rare\"", json1);

        var roundtripped = new EntityStore();
        serializer.ReadIntoStore(roundtripped, json1);
        Assert.Equal(8, roundtripped.Count);

        var hero = roundtripped.GetEntityById(2);
        Assert.Equal(2, hero.GetRelations<EquippedItemLink>().Length);
        Assert.Equal(2, hero.GetRelations<InventoryStackRelation>().Length);
        Assert.True(hero.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out var arrows));
        Assert.Equal(20, arrows.Quantity);

        string json3 = serializer.WriteToString(roundtripped);
        Assert.Equal(json1, json3);
    }

    [Fact]
    public void EnumRename_LoadsLegacyAliasAndCanonicalKey_AndWritesCanonicalKey()
    {
        var registry = new FrifloSerializationRegistry()
            .RegisterEnum(
                new EnumKeyMap<RenamedEquipmentSlotV2>("inv.enum.equipment_slot")
                    .Add(RenamedEquipmentSlotV2.Head, "head", "Head")
                    .Add(RenamedEquipmentSlotV2.Chest, "chest", "Chest")
                    .Add(RenamedEquipmentSlotV2.PrimaryHand, "main_hand", "MainHand")
                    .Add(RenamedEquipmentSlotV2.SecondaryHand, "off_hand", "OffHand")
                    .Add(RenamedEquipmentSlotV2.Ring, "ring", "Ring"))
            .RegisterComponent<RenamedSlotHolder>(
                "inv.slot_holder",
                write: (w, c) => w.WriteEnum("slot", c.ActiveSlot),
                read: r => new RenamedSlotHolder { ActiveSlot = r.ReadEnum<RenamedEquipmentSlotV2>("slot") });

        var serializer = new FrifloStoreSerializer(registry);

        const string mixedJson = """
        [
          { "id": 1, "components": { "inv.slot_holder": { "slot": "MainHand" } } },
          { "id": 2, "components": { "inv.slot_holder": { "slot": "main_hand" } } },
          { "id": 3, "components": { "inv.slot_holder": { "slot": "OffHand" } } }
        ]
        """;

        var store = new EntityStore();
        serializer.ReadIntoStore(store, mixedJson);

        Assert.Equal(RenamedEquipmentSlotV2.PrimaryHand, store.GetEntityById(1).GetComponent<RenamedSlotHolder>().ActiveSlot);
        Assert.Equal(RenamedEquipmentSlotV2.PrimaryHand, store.GetEntityById(2).GetComponent<RenamedSlotHolder>().ActiveSlot);
        Assert.Equal(RenamedEquipmentSlotV2.SecondaryHand, store.GetEntityById(3).GetComponent<RenamedSlotHolder>().ActiveSlot);

        string written = serializer.WriteToString(store);
        Assert.Contains("\"slot\": \"main_hand\"", written);
        Assert.Contains("\"slot\": \"off_hand\"", written);
        Assert.DoesNotContain("MainHand", written);
        Assert.DoesNotContain("PrimaryHand", written);
    }

    [Fact]
    public void TwoPassLoad_ResolvesForwardReferences_AcrossChildrenLinkComponentLinkRelationAndEnumKeyRelation()
    {
        var registry = PilotInventorySerialization.CreateRegistry()
            .RegisterValueRelation<RarityCountRelation>(
                "inv.rarity_count",
                write: (w, rel) =>
                {
                    w.WriteEnum("rarity", rel.Rarity);
                    w.WriteInt32("count", rel.Count);
                },
                read: r => new RarityCountRelation
                {
                    Rarity = r.ReadEnum<ItemRarity>("rarity"),
                    Count = r.ReadInt32("count")
                });

        var serializer = new FrifloStoreSerializer(registry);

        // Entity 1 aparece primero y referencia por children, ILinkComponent e ILinkRelation
        // a entidades 50, 99 y 200 definidas después; además tiene 3 tipos de relación simultáneos.
        const string forwardRefJson = """
        [
          {
            "id": 1,
            "children": [ 50, 99 ],
            "components": {
              "inv.guild_member_link": { "guild": 200 },
              "inv.equipped_item_link": [
                { "item": 50, "slot": "main_hand" },
                { "item": 99, "slot": "OffHand" }
              ],
              "inv.inventory_stack": [
                { "item_code": "potion_small", "quantity": 4 }
              ],
              "inv.rarity_count": [
                { "rarity": "Rare", "count": 1 },
                { "rarity": "legendary", "count": 3 }
              ]
            },
            "tags": [ "inv.tag.character" ]
          },
          {
            "id": 50,
            "components": {
              "inv.equipment_stats": { "slot": "main_hand", "attack_bonus": 10, "defense_bonus": 0 }
            },
            "tags": [ "inv.tag.item", "inv.tag.equipment", "inv.tag.backpack_item" ]
          },
          {
            "id": 99,
            "components": {
              "inv.equipment_stats": { "slot": "off_hand", "attack_bonus": 0, "defense_bonus": 8 }
            },
            "tags": [ "inv.tag.item", "inv.tag.equipment", "inv.tag.backpack_item" ]
          },
          {
            "id": 200,
            "components": {
              "inv.guild_info": { "max_members": 25 }
            },
            "tags": [ "inv.tag.guild" ]
          }
        ]
        """;

        var store = new EntityStore();
        serializer.ReadIntoStore(store, forwardRefJson);

        Assert.Equal(4, store.Count);
        var hero = store.GetEntityById(1);
        var sword = store.GetEntityById(50);
        var shield = store.GetEntityById(99);
        var guild = store.GetEntityById(200);

        Assert.Equal(guild, hero.GetComponent<GuildMemberLink>().Guild);
        Assert.Equal(2, hero.ChildEntities.Count);
        Assert.Equal(hero, sword.Parent);
        Assert.Equal(hero, shield.Parent);

        Assert.Equal(2, hero.GetRelations<EquippedItemLink>().Length);
        Assert.True(hero.TryGetRelation<EquippedItemLink, Entity>(sword, out var sLink));
        Assert.Equal(EquipmentSlot.MainHand, sLink.Slot);
        Assert.True(hero.TryGetRelation<EquippedItemLink, Entity>(shield, out var shLink));
        Assert.Equal(EquipmentSlot.OffHand, shLink.Slot);

        Assert.True(hero.TryGetRelation<InventoryStackRelation, string>("potion_small", out var pot));
        Assert.Equal(4, pot.Quantity);

        Assert.True(hero.TryGetRelation<RarityCountRelation, ItemRarity>(ItemRarity.Rare, out var rareCount));
        Assert.Equal(1, rareCount.Count);
        Assert.True(hero.TryGetRelation<RarityCountRelation, ItemRarity>(ItemRarity.Legendary, out var legCount));
        Assert.Equal(3, legCount.Count);

        // Roundtrip mantiene las 3 relaciones y claves canónicas
        string written = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, written);
        Assert.Equal(2, restored.GetEntityById(1).GetRelations<EquippedItemLink>().Length);
        Assert.Equal(1, restored.GetEntityById(1).GetRelations<InventoryStackRelation>().Length);
        Assert.Equal(2, restored.GetEntityById(1).GetRelations<RarityCountRelation>().Length);
    }

    [Fact]
    public void ReadIntoStore_FailsExplicitlyOnNonEmptyStore_AndPreservesExistingEntities()
    {
        var serializer = PilotInventorySerialization.CreateSerializer();
        var store = new EntityStore();
        var existing = InventoryFactory.CreateGuild(store, "g_existing", "Existente", 10);

        var ex = Assert.Throws<FrifloSerializationException>(() => serializer.ReadIntoStore(store, "[]"));
        Assert.Equal(FrifloSerializationErrorKind.NonEmptyStore, ex.Kind);
        Assert.Equal(1, store.Count);
        Assert.Equal("g_existing", existing.GetComponent<IdentityData>().Code);
    }

    [Theory]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } }, "tags": [ "inv.tag.guild" ] },
          { "id": 2, "components": { "inv.item_data": { "rarity": "MythicUnknown", "weight": 1, "value": 1 } } }
        ]
        """,
        FrifloSerializationErrorKind.UnknownEnumValue)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "components": { "inv.equipped_item_link": [ { "item": 1, "slot": "InvalidSlot" } ] } }
        ]
        """,
        FrifloSerializationErrorKind.UnknownEnumValue)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "children": [ 999 ] }
        ]
        """,
        FrifloSerializationErrorKind.MissingTargetEntity)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "components": { "inv.guild_member_link": { "guild": 999 } } }
        ]
        """,
        FrifloSerializationErrorKind.MissingTargetEntity)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "components": { "inv.equipped_item_link": [ { "item": 999, "slot": "main_hand" } ] } }
        ]
        """,
        FrifloSerializationErrorKind.MissingTargetEntity)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "components": { "inv.unknown_component": { "x": 1 } } }
        ]
        """,
        FrifloSerializationErrorKind.UnknownComponentKey)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "tags": [ "inv.tag.unknown" ] }
        ]
        """,
        FrifloSerializationErrorKind.UnknownTagKey)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "components": { "inv.guild_info": { "max_members": 10, "extra_unknown": 5 } } }
        ]
        """,
        FrifloSerializationErrorKind.UnknownFieldKey)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 2, "unknownRootProp": true }
        ]
        """,
        FrifloSerializationErrorKind.UnknownEntityProperty)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": { "max_members": 10 } } },
          { "id": 1, "components": { "inv.guild_info": { "max_members": 20 } } }
        ]
        """,
        FrifloSerializationErrorKind.DuplicateEntityId)]
    [InlineData(
        """
        [
          { "id": 1, "children": [ 2 ] },
          { "id": 2, "children": [ 1 ] }
        ]
        """,
        FrifloSerializationErrorKind.InvalidHierarchy)]
    [InlineData(
        """
        [
          { "id": 1, "children": [ 1 ] }
        ]
        """,
        FrifloSerializationErrorKind.InvalidHierarchy)]
    [InlineData(
        """
        [
          { "id": 1, "children": [ 3 ] },
          { "id": 2, "children": [ 3 ] },
          { "id": 3 }
        ]
        """,
        FrifloSerializationErrorKind.InvalidHierarchy)]
    [InlineData(
        """
        [
          { "id": 1, "components": { "inv.guild_info": {} } }
        ]
        """,
        FrifloSerializationErrorKind.MissingRequiredField)]
    [InlineData("{ not valid json", FrifloSerializationErrorKind.InvalidJson)]
    public void ReadIntoStore_FailsAtomically_LeavingTargetStoreCompletelyEmpty(
        string invalidJson,
        FrifloSerializationErrorKind expectedKind)
    {
        var serializer = PilotInventorySerialization.CreateSerializer();
        var store = new EntityStore();

        var ex = Assert.Throws<FrifloSerializationException>(() => serializer.ReadIntoStore(store, invalidJson));
        Assert.Equal(expectedKind, ex.Kind);
        Assert.Equal(0, store.Count);

        bool ok = serializer.TryReadIntoStore(store, invalidJson, out var tryError);
        Assert.False(ok);
        Assert.NotNull(tryError);
        Assert.Equal(expectedKind, tryError.Kind);
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void WriteToString_FailsExplicitly_OnUnregisteredRuntimeComponentOrTag()
    {
        var serializer = PilotInventorySerialization.CreateSerializer();

        var storeWithUnknownComponent = new EntityStore();
        storeWithUnknownComponent.CreateEntity(new UnregisteredProbeComponent { Value = 42 });
        var compEx = Assert.Throws<FrifloSerializationException>(() => serializer.WriteToString(storeWithUnknownComponent));
        Assert.Equal(FrifloSerializationErrorKind.UnregisteredRuntimeType, compEx.Kind);

        var storeWithUnknownTag = new EntityStore();
        storeWithUnknownTag.CreateEntity(Tags.Get<UnregisteredProbeTag>());
        var tagEx = Assert.Throws<FrifloSerializationException>(() => serializer.WriteToString(storeWithUnknownTag));
        Assert.Equal(FrifloSerializationErrorKind.UnregisteredRuntimeType, tagEx.Kind);
    }

    [Fact]
    public void EnumKeyMap_RejectsDuplicateKeysAliasesOrValues()
    {
        var map = new EnumKeyMap<ItemRarity>("inv.enum.item_rarity")
            .Add(ItemRarity.Common, "common", "Common");

        Assert.Throws<ArgumentException>(() => map.Add(ItemRarity.Common, "common2"));
        Assert.Throws<ArgumentException>(() => map.Add(ItemRarity.Rare, "common"));
        Assert.Throws<ArgumentException>(() => map.Add(ItemRarity.Rare, "Common"));
        Assert.Throws<ArgumentException>(() => map.Add(ItemRarity.Rare, "rare", "common"));
        Assert.Throws<ArgumentException>(() => map.Add(ItemRarity.Rare, "rare", "  "));
    }

    [Fact]
    public void WriteAndRead_EmptyStore_RoundtripsToEmptyJsonArray()
    {
        var serializer = PilotInventorySerialization.CreateSerializer();
        var emptyStore = new EntityStore();

        string json = serializer.WriteToString(emptyStore);
        Assert.Equal("[]\n", json);

        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        Assert.Equal(0, restored.Count);
    }

    [Fact]
    public void Roundtrip_AllPrimitiveAndNullableFieldTypes_IncludingNullableEnum()
    {
        var registry = new FrifloSerializationRegistry()
            .RegisterEnum(
                new EnumKeyMap<EquipmentSlot>("inv.enum.equipment_slot")
                    .Add(EquipmentSlot.MainHand, "main_hand", "MainHand")
                    .Add(EquipmentSlot.Ring, "ring", "Ring"))
            .RegisterComponent<AllPrimitivesProbe>(
                "inv.primitives_probe",
                write: (w, c) =>
                {
                    w.WriteNullableString("note", c.Note);
                    w.WriteInt64("big_id", c.BigId);
                    w.WriteByte("flags", c.Flags);
                    w.WriteSingle("ratio", c.Ratio);
                    w.WriteDouble("precise", c.Precise);
                    w.WriteDecimal("price", c.Price);
                    w.WriteBoolean("active", c.Active);
                    w.WriteGuid("correlation_id", c.CorrelationId);
                    w.WriteNullableEnum("optional_slot", c.OptionalSlot);
                },
                read: r => new AllPrimitivesProbe
                {
                    Note = r.ReadNullableString("note"),
                    BigId = r.ReadInt64("big_id"),
                    Flags = r.ReadByte("flags"),
                    Ratio = r.ReadSingle("ratio"),
                    Precise = r.ReadDouble("precise"),
                    Price = r.ReadDecimal("price"),
                    Active = r.ReadBoolean("active"),
                    CorrelationId = r.ReadGuid("correlation_id"),
                    OptionalSlot = r.ReadNullableEnum<EquipmentSlot>("optional_slot")
                });

        var serializer = new FrifloStoreSerializer(registry);
        var guid = Guid.Parse("11223344-5566-7788-99aa-bbccddeeff00");

        var store = new EntityStore();
        var e1 = store.CreateEntity(new AllPrimitivesProbe
        {
            Note = "hola",
            BigId = 9_000_000_000L,
            Flags = 250,
            Ratio = 1.5f,
            Precise = 3.1415926535,
            Price = 123.45m,
            Active = true,
            CorrelationId = guid,
            OptionalSlot = EquipmentSlot.Ring
        });
        var e2 = store.CreateEntity(new AllPrimitivesProbe
        {
            Note = null,
            BigId = -42L,
            Flags = 0,
            Ratio = 0f,
            Precise = 0d,
            Price = 0m,
            Active = false,
            CorrelationId = Guid.Empty,
            OptionalSlot = null
        });

        string json = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);

        var r1 = restored.GetEntityById(e1.Id).GetComponent<AllPrimitivesProbe>();
        Assert.Equal("hola", r1.Note);
        Assert.Equal(9_000_000_000L, r1.BigId);
        Assert.Equal((byte)250, r1.Flags);
        Assert.Equal(1.5f, r1.Ratio);
        Assert.Equal(3.1415926535, r1.Precise);
        Assert.Equal(123.45m, r1.Price);
        Assert.True(r1.Active);
        Assert.Equal(guid, r1.CorrelationId);
        Assert.Equal(EquipmentSlot.Ring, r1.OptionalSlot);

        var r2 = restored.GetEntityById(e2.Id).GetComponent<AllPrimitivesProbe>();
        Assert.Null(r2.Note);
        Assert.Null(r2.OptionalSlot);
        Assert.False(r2.Active);
    }

    [Theory]
    [InlineData("""[ { "id": 1, "components": { "inv.guild_info": [] } } ]""", FrifloSerializationErrorKind.InvalidFieldType)]
    [InlineData("""[ { "id": 1, "components": { "inv.inventory_stack": {} } } ]""", FrifloSerializationErrorKind.InvalidFieldType)]
    [InlineData("""[ { "id": 1, "components": { "inv.item_data": { "rarity": 2, "weight": 1, "value": 1 } } } ]""", FrifloSerializationErrorKind.InvalidFieldType)]
    [InlineData("""[ { "id": 0 } ]""", FrifloSerializationErrorKind.InvalidEntityId)]
    public void ReadIntoStore_Stream_FailsAtomicallyOnTypeAndIdErrors(string invalidJson, FrifloSerializationErrorKind expectedKind)
    {
        var serializer = PilotInventorySerialization.CreateSerializer();
        var store = new EntityStore();

        using var ms = new MemoryStream(Encoding.UTF8.GetBytes(invalidJson));
        var ex = Assert.Throws<FrifloSerializationException>(() => serializer.ReadIntoStore(store, ms));
        Assert.Equal(expectedKind, ex.Kind);
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void ReadWithDefaultValues_AppliesDefaultsOnlyWhenFieldIsAbsent_AndFailsOnWrongType()
    {
        var defaultGuid = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");
        var registry = new FrifloSerializationRegistry()
            .RegisterEnum(
                new EnumKeyMap<EquipmentSlot>("inv.enum.equipment_slot")
                    .Add(EquipmentSlot.MainHand, "main_hand", "MainHand")
                    .Add(EquipmentSlot.Ring, "ring", "Ring"))
            .RegisterComponent<AllPrimitivesProbe>(
                "inv.primitives_probe",
                write: (w, c) =>
                {
                    w.WriteString("note", c.Note ?? "");
                    w.WriteInt64("big_id", c.BigId);
                    w.WriteByte("flags", c.Flags);
                    w.WriteSingle("ratio", c.Ratio);
                    w.WriteDouble("precise", c.Precise);
                    w.WriteDecimal("price", c.Price);
                    w.WriteBoolean("active", c.Active);
                    w.WriteGuid("correlation_id", c.CorrelationId);
                    w.WriteEnum("optional_slot", c.OptionalSlot ?? EquipmentSlot.Ring);
                },
                read: r => new AllPrimitivesProbe
                {
                    Note = r.ReadString("note", "default_note"),
                    BigId = r.ReadInt64("big_id", 77L),
                    Flags = r.ReadByte("flags", (byte)9),
                    Ratio = r.ReadSingle("ratio", 2.5f),
                    Precise = r.ReadDouble("precise", 6.25d),
                    Price = r.ReadDecimal("price", 19.95m),
                    Active = r.ReadBoolean("active", true),
                    CorrelationId = r.ReadGuid("correlation_id", defaultGuid),
                    OptionalSlot = r.ReadEnum("optional_slot", EquipmentSlot.Ring)
                });

        var serializer = new FrifloStoreSerializer(registry);
        var store = new EntityStore();

        // Componente vacío: todos los campos ausentes deben recibir su defaultValue
        serializer.ReadIntoStore(store, """[ { "id": 1, "components": { "inv.primitives_probe": {} } } ]""");
        var loaded = store.GetEntityById(1).GetComponent<AllPrimitivesProbe>();
        Assert.Equal("default_note", loaded.Note);
        Assert.Equal(77L, loaded.BigId);
        Assert.Equal((byte)9, loaded.Flags);
        Assert.Equal(2.5f, loaded.Ratio);
        Assert.Equal(6.25d, loaded.Precise);
        Assert.Equal(19.95m, loaded.Price);
        Assert.True(loaded.Active);
        Assert.Equal(defaultGuid, loaded.CorrelationId);
        Assert.Equal(EquipmentSlot.Ring, loaded.OptionalSlot);

        // Campo presente pero con tipo erróneo debe seguir fallando atómicamente
        var badStore = new EntityStore();
        var ex = Assert.Throws<FrifloSerializationException>(() =>
            serializer.ReadIntoStore(badStore, """[ { "id": 1, "components": { "inv.primitives_probe": { "active": "yes" } } } ]"""));
        Assert.Equal(FrifloSerializationErrorKind.InvalidFieldType, ex.Kind);
        Assert.Equal(0, badStore.Count);
    }
}
