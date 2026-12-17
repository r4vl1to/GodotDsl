using System.Text;
using Friflo.Engine.ECS;
using Friflo.Engine.ECS.Serialize;
using Friflo.Json.Fliox;
using Pilot.Inventory.Generated;
using Pilot.Inventory.Manual;
using Xunit;

namespace Pilot.Inventory.Tests;

public enum RenamedSlotV2
{
    [EnumValue("main_hand")] PrimaryHand = 2,
    [EnumValue("off_hand")] SecondaryHand = 3
}

[ComponentKey("inv.rename_probe")]
public struct RenamedStatsV2 : IComponent
{
    [Serialize("lvl")] public int ExperienceLevel;
    [Serialize("gold")] public int Coins;
}

[TagName("inv.tag.rename_probe")]
public struct RenamedTagV2 : ITag { }

[ComponentKey("inv.enum_probe")]
public struct EnumProbeComponent : IComponent
{
    [Serialize("slot")] public RenamedSlotV2 ActiveSlot;
}

[ComponentKey("inv.rename_link_comp")]
public struct RenamedLinkCompV2 : ILinkComponent
{
    [Serialize("target_ref")] public Entity TargetEntity;
    public Entity GetIndexedValue() => TargetEntity;
}

[ComponentKey("inv.rename_link_rel")]
public struct RenamedLinkRelV2 : ILinkRelation
{
    [Serialize("item_ref")] public Entity TargetItem;
    [Serialize("rank")] public int Priority;
    public Entity GetRelationKey() => TargetItem;
}

[ComponentKey("inv.rename_val_rel")]
public struct RenamedValRelV2 : IRelation<string>
{
    [Serialize("code")] public string KeyCode;
    [Serialize("qty")] public int Amount;
    public string GetRelationKey() => KeyCode;
}

[ComponentKey("inv.diag.int_rel")]
public struct DiagnosticIntRelation : IRelation<int>
{
    public int ItemId;
    public int Quantity;
    public int GetRelationKey() => ItemId;
}

[ComponentKey("inv.diag.enum_rel")]
public struct DiagnosticEnumRelation : IRelation<ItemRarity>
{
    public ItemRarity Rarity;
    public int Count;
    public ItemRarity GetRelationKey() => Rarity;
}

public class InventoryPilotTests
{
    [Fact]
    public void CreateEntities_CompositionInheritance_AndPartialHook()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 250);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        Assert.True(hero.Tags.Has<CharacterTag>());
        Assert.True(sword.Tags.Has<ItemTag>());
        Assert.True(sword.Tags.Has<EquipmentTag>());
        Assert.True(hero.TryGetRelation<InventoryStackRelation, string>("potion_small", out var starterPotions));
        Assert.Equal(2, starterPotions.Quantity);
    }

    [Fact]
    public void Containment_BackpackAndBankTags_AreSeparated_AndWeightCountsOnlyBackpack()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 1, maxWeight: 100, gold: 0);
        var torch = InventoryFactory.CreateItem(store, "i_torch", "Antorcha", ItemRarity.Common, weight: 2, value: 5);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Common, weight: 6, value: 20,
            slot: EquipmentSlot.MainHand, attackBonus: 5, defenseBonus: 0);
        var ingot = InventoryFactory.CreateItem(store, "i_ingot", "Lingote", ItemRarity.Rare, weight: 25, value: 300);

        InventoryFactory.AddBackpackItem(hero, torch);
        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.AddBankItem(hero, ingot);

        Assert.Equal(3, hero.ChildEntities.Count);
        Assert.Equal(2, InventoryFactory.GetBackpackItems(hero).Count);
        Assert.Single(InventoryFactory.GetBankItems(hero));
        Assert.Equal(8, InventoryLogic.CalculateCarriedWeight(hero));
        Assert.Equal(25, InventoryLogic.CalculateBankWeight(hero));

        // Mover de banco a mochila actualiza las etiquetas de contención de forma exclusiva
        InventoryFactory.AddBackpackItem(hero, ingot);
        Assert.Equal(3, InventoryFactory.GetBackpackItems(hero).Count);
        Assert.Empty(InventoryFactory.GetBankItems(hero));
        Assert.True(ingot.Tags.Has<BackpackItemTag>());
        Assert.False(ingot.Tags.Has<BankItemTag>());
        Assert.Equal(33, InventoryLogic.CalculateCarriedWeight(hero));
    }

    [Fact]
    public void DeleteCharacterCascade_DeletesContainedItems_PreservesGuildAndUpdatesIncomingLinks()
    {
        var store = new EntityStore();
        var guild = InventoryFactory.CreateGuild(store, "g_rangers", "Rangers", maxMembers: 50);
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);

        InventoryFactory.SetGuild(hero, guild);
        InventoryFactory.SetGuild(ally, guild);

        var bagItem = InventoryFactory.CreateItem(store, "i_rope", "Cuerda", ItemRarity.Common, weight: 3, value: 5);
        var bankItem = InventoryFactory.CreateItem(store, "i_gem", "Gema", ItemRarity.Epic, weight: 1, value: 500);
        InventoryFactory.AddBackpackItem(hero, bagItem);
        InventoryFactory.AddBankItem(hero, bankItem);

        Assert.Equal(2, IndexExtensions.GetIncomingLinks<GuildMemberLink>(guild).Count);

        InventoryFactory.DeleteCharacterCascade(hero);

        Assert.True(hero.IsNull);
        Assert.True(bagItem.IsNull);
        Assert.True(bankItem.IsNull);
        Assert.False(guild.IsNull);
        Assert.False(ally.IsNull);

        var remainingMembers = IndexExtensions.GetIncomingLinks<GuildMemberLink>(guild);
        Assert.Single(remainingMembers);
        Assert.Equal(ally, remainingMembers[0].Entity);
    }

    [Fact]
    public void GuildLink_ILinkComponent_AndIncomingLinks()
    {
        var store = new EntityStore();
        var guild = InventoryFactory.CreateGuild(store, "g_rangers", "Rangers", maxMembers: 50);
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);

        InventoryFactory.SetGuild(hero, guild);
        InventoryFactory.SetGuild(ally, guild);

        var members = IndexExtensions.GetIncomingLinks<GuildMemberLink>(guild);
        Assert.Equal(2, members.Count);

        InventoryFactory.ClearGuild(ally);
        Assert.Single(IndexExtensions.GetIncomingLinks<GuildMemberLink>(guild));
    }

    [Fact]
    public void EquipItem_ILinkRelation_IncomingLinks_AndUniqueSlotValidation()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);
        var axe = InventoryFactory.CreateEquipment(
            store, "eq_axe", "Hacha", ItemRarity.Common, weight: 7, value: 100,
            slot: EquipmentSlot.MainHand, attackBonus: 14, defenseBonus: 0);
        var shield = InventoryFactory.CreateEquipment(
            store, "eq_shield", "Escudo", ItemRarity.Uncommon, weight: 8, value: 95,
            slot: EquipmentSlot.OffHand, attackBonus: 1, defenseBonus: 12);

        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.AddBackpackItem(hero, axe);
        InventoryFactory.AddBackpackItem(hero, shield);
        InventoryFactory.EquipItem(hero, sword);
        InventoryFactory.EquipItem(hero, shield);

        Assert.Equal(2, hero.GetRelations<EquippedItemLink>().Length);
        var swordHolders = RelationExtensions.GetIncomingLinks<EquippedItemLink>(sword);
        Assert.Single(swordHolders);
        Assert.Equal(hero, swordHolders[0].Entity);

        // No permite equipar otro objeto en el mismo slot MainHand
        Assert.False(InventoryFactory.TryEquipItem(hero, axe));
        Assert.Throws<InvalidOperationException>(() => InventoryFactory.EquipItem(hero, axe));

        // Re-equipar el mismo objeto en su slot es idempotente
        Assert.True(InventoryFactory.TryEquipItem(hero, sword));

        // Tras desequipar, permite equipar el reemplazo
        Assert.True(InventoryFactory.UnequipItem(hero, sword));
        Assert.True(InventoryFactory.TryEquipItem(hero, axe));
        Assert.Equal(2, hero.GetRelations<EquippedItemLink>().Length);
    }

    [Fact]
    public void EquipItem_RejectsSilentSlotMove_WhenAlreadyEquippedItemChangesSlot()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.EquipItem(hero, sword);

        var updatedStats = sword.GetComponent<EquipmentStats>();
        updatedStats.Slot = EquipmentSlot.OffHand;
        sword.AddComponent(updatedStats);

        Assert.False(InventoryFactory.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => InventoryFactory.EquipItem(hero, sword));

        // La relación original no fue sobreescrita silenciosamente
        var links = hero.GetRelations<EquippedItemLink>();
        Assert.Equal(1, links.Length);
        Assert.Equal(EquipmentSlot.MainHand, links[0].Slot);

        // Tras desequipar explícitamente, sí puede equiparse en el nuevo slot
        Assert.True(InventoryFactory.UnequipItem(hero, sword));
        Assert.True(InventoryFactory.TryEquipItem(hero, sword));
        Assert.Equal(EquipmentSlot.OffHand, hero.GetRelations<EquippedItemLink>()[0].Slot);
    }

    [Fact]
    public void EquipItem_RequiresItemInOwnBackpack_RejectsUnownedBankOrOtherOwner()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        // Sin dueño: rechazado
        Assert.False(InventoryFactory.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => InventoryFactory.EquipItem(hero, sword));

        // En el banco propio: rechazado
        InventoryFactory.AddBankItem(hero, sword);
        Assert.False(InventoryFactory.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => InventoryFactory.EquipItem(hero, sword));

        // En la mochila de otro personaje: rechazado
        InventoryFactory.AddBackpackItem(ally, sword);
        Assert.False(InventoryFactory.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => InventoryFactory.EquipItem(hero, sword));

        // En la mochila del propio personaje: permitido
        InventoryFactory.AddBackpackItem(hero, sword);
        Assert.True(InventoryFactory.TryEquipItem(hero, sword));
    }

    [Fact]
    public void ContainmentMove_UnequipsOnOwnerChangeOrBank_ButPreservesEquipOnSameOwnerBackpack()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.EquipItem(hero, sword);

        // Repetir AddBackpackItem sobre el mismo personaje NO debe desequiparlo
        InventoryFactory.AddBackpackItem(hero, sword);
        Assert.Equal(1, hero.GetRelations<EquippedItemLink>().Length);

        // Mover al banco lo desequipa
        InventoryFactory.AddBankItem(hero, sword);
        Assert.Equal(0, hero.GetRelations<EquippedItemLink>().Length);
        Assert.Empty(RelationExtensions.GetIncomingLinks<EquippedItemLink>(sword));

        // Reequipar en mochila propia y mover a la mochila de otro personaje lo desequipa del anterior
        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.EquipItem(hero, sword);
        InventoryFactory.AddBackpackItem(ally, sword);

        Assert.Equal(0, hero.GetRelations<EquippedItemLink>().Length);
        Assert.Equal(ally, sword.Parent);
        Assert.True(sword.Tags.Has<BackpackItemTag>());
    }

    [Fact]
    public void FactoryHelpers_ValidateEntityClassTags_RejectWrongEntityType()
    {
        var store = new EntityStore();
        var guild = InventoryFactory.CreateGuild(store, "g_rangers", "Rangers", maxMembers: 50);
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var torch = InventoryFactory.CreateItem(store, "i_torch", "Antorcha", ItemRarity.Common, weight: 2, value: 5);

        Assert.Throws<ArgumentException>(() => InventoryFactory.AddBackpackItem(hero, guild));
        Assert.Throws<ArgumentException>(() => InventoryFactory.AddBackpackItem(torch, torch));
        Assert.Throws<ArgumentException>(() => InventoryFactory.TryEquipItem(hero, torch));
        Assert.Throws<ArgumentException>(() => InventoryFactory.SetGuild(torch, guild));
        Assert.Throws<ArgumentException>(() => InventoryFactory.SetGuild(hero, hero));
    }

    [Fact]
    public void InventoryStacks_IRelation_AccumulatesAndRemovesAtZero()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 1, maxWeight: 100, gold: 0);

        InventoryFactory.AddStack(hero, "arrow_iron", 15);
        InventoryFactory.AddStack(hero, "arrow_iron", 5);
        Assert.True(hero.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out var arrows));
        Assert.Equal(20, arrows.Quantity);

        InventoryFactory.AddStack(hero, "arrow_iron", -20);
        Assert.False(hero.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out _));
    }

    [Fact]
    public void CommandBuffer_InsideQuery_AppliesStructuralChangesSafely()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 0);
        var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 0);

        var cb = store.GetCommandBuffer();
        store.Query<CharacterStats>().ForEachEntity((ref CharacterStats stats, Entity e) =>
        {
            if (stats.Level >= 5)
            {
                cb.AddTag<QuestBoundTag>(e.Id);
            }
        });
        cb.Playback();

        Assert.True(hero.Tags.Has<QuestBoundTag>());
        Assert.False(ally.Tags.Has<QuestBoundTag>());
    }

    [Fact]
    public void MutationByRef_DoesNotRaiseEvents_WhileAddComponentHelperDoes()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 250);

        int storeAddedEvents = 0;
        int entityChangedEvents = 0;
        store.OnComponentAdded += args =>
        {
            if (args.Type == typeof(CharacterStats)) storeAddedEvents++;
        };
        hero.OnComponentChanged += args =>
        {
            if (args.Type == typeof(CharacterStats)) entityChangedEvents++;
        };

        ref var statsRef = ref hero.GetComponent<CharacterStats>();
        statsRef.Gold += 10;
        Assert.Equal(0, storeAddedEvents);
        Assert.Equal(0, entityChangedEvents);

        var updated = hero.GetComponent<CharacterStats>();
        updated.Gold += 15;
        InventoryFactory.SetCharacterStats(hero, in updated);
        Assert.Equal(1, storeAddedEvents);
        Assert.Equal(1, entityChangedEvents);
        Assert.Equal(275, hero.GetComponent<CharacterStats>().Gold);
    }

    [Fact]
    public void EntitySerializer_Roundtrip_ComponentsChildrenLinksAndRelations()
    {
        var store = new EntityStore();
        var guild = InventoryFactory.CreateGuild(store, "g_rangers", "Rangers", maxMembers: 50);
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 275);
        var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);
        var torch = InventoryFactory.CreateItem(store, "i_torch", "Antorcha", ItemRarity.Common, weight: 2, value: 5);
        var ingot = InventoryFactory.CreateItem(store, "i_ingot", "Lingote", ItemRarity.Rare, weight: 25, value: 300);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        InventoryFactory.AddBackpackItem(hero, torch);
        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.AddBankItem(hero, ingot);
        InventoryFactory.SetGuild(hero, guild);
        InventoryFactory.EquipItem(hero, sword);
        InventoryFactory.AddStack(ally, "arrow_iron", 12);

        var serializer = new EntitySerializer();
        using var ms = new MemoryStream();
        serializer.WriteStore(store, ms);

        ms.Position = 0;
        var restored = new EntityStore();
        var result = serializer.ReadIntoStore(restored, ms);
        Assert.Null(result.error);

        var restoredHero = restored.GetEntityById(hero.Id);
        var restoredAlly = restored.GetEntityById(ally.Id);
        var restoredGuild = restored.GetEntityById(guild.Id);

        Assert.False(restoredHero.IsNull);
        Assert.True(restoredHero.TryGetComponent(out IdentityData id));
        Assert.Equal("c_aria", id.Code);
        Assert.True(restoredHero.TryGetComponent(out CharacterStats stats));
        Assert.Equal(275, stats.Gold);
        Assert.Equal(3, restoredHero.ChildEntities.Count);
        Assert.Equal(2, InventoryFactory.GetBackpackItems(restoredHero).Count);
        Assert.Single(InventoryFactory.GetBankItems(restoredHero));
        Assert.True(restoredHero.TryGetComponent(out GuildMemberLink guildLink));
        Assert.Equal(restoredGuild, guildLink.Guild);
        Assert.Equal(1, restoredHero.GetRelations<EquippedItemLink>().Length);

        // ally solo tiene IRelation<string> (InventoryStackRelation): roundtrip completo
        Assert.True(restoredAlly.TryGetRelation<InventoryStackRelation, string>("potion_small", out var allyPotions));
        Assert.Equal(2, allyPotions.Quantity);
        Assert.True(restoredAlly.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out var allyArrows));
        Assert.Equal(12, allyArrows.Quantity);
    }

    [Fact]
    public void EntitySerializer_ComponentKeyTagNameAndSerialize_SurviveStructTagAndFieldRenames()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 250);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);
        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.EquipItem(hero, sword);

        var serializer = new EntitySerializer();
        using var ms = new MemoryStream();
        serializer.WriteStore(store, ms);
        var json = Encoding.UTF8.GetString(ms.ToArray());

        Assert.Contains("\"inv.character_stats\"", json);
        Assert.Contains("\"inv.tag.character\"", json);
        Assert.Contains("\"level\":5", json);
        Assert.Contains("\"gold\":250", json);
        Assert.Contains("\"rarity\":\"Rare\"", json);
        Assert.Contains("\"slot\":\"MainHand\"", json);
        Assert.DoesNotContain("\"CharacterStats\"", json);
        Assert.DoesNotContain("\"CharacterTag\"", json);
        Assert.DoesNotContain("\"Level\"", json);
        Assert.DoesNotContain("\"Gold\"", json);

        // Simula carga de una partida guardada cuyo JSON usa únicamente claves estables M0,
        // tras renombrar struct, tag y campos (Level -> ExperienceLevel, Gold -> Coins).
        const string legacySaveJson = """
        [
          {
            "id": 10,
            "components": {
              "inv.rename_probe": { "lvl": 9, "gold": 777 }
            },
            "tags": [
              "inv.tag.rename_probe"
            ]
          }
        ]
        """;

        using var readStream = new MemoryStream(Encoding.UTF8.GetBytes(legacySaveJson));
        var restored = new EntityStore();
        var result = serializer.ReadIntoStore(restored, readStream);
        Assert.Null(result.error);

        var loaded = restored.GetEntityById(10);
        Assert.False(loaded.IsNull);
        Assert.True(loaded.Tags.Has<RenamedTagV2>());
        Assert.True(loaded.TryGetComponent(out RenamedStatsV2 stats));
        Assert.Equal(9, stats.ExperienceLevel);
        Assert.Equal(777, stats.Coins);
    }

    [Fact]
    public void EntitySerializer_EnumMemberRename_BreaksNativeSerializationEvenWithEnumValue()
    {
        var store = new EntityStore();
        store.CreateEntity(new EnumProbeComponent { ActiveSlot = RenamedSlotV2.PrimaryHand });

        var serializer = new EntitySerializer();
        using var writeStream = new MemoryStream();
        serializer.WriteStore(store, writeStream);
        var writtenJson = Encoding.UTF8.GetString(writeStream.ToArray());

        // Friflo 3.6.0 ignora [EnumValue("main_hand")] y emite el nombre C# del miembro.
        Assert.Contains("\"slot\":\"PrimaryHand\"", writtenJson);
        Assert.DoesNotContain("\"main_hand\"", writtenJson);

        const string legacyEnumJson = """
        [
          {
            "id": 11,
            "components": {
              "inv.enum_probe": { "slot": "MainHand" }
            }
          }
        ]
        """;

        using var readStream = new MemoryStream(Encoding.UTF8.GetBytes(legacyEnumJson));
        var restored = new EntityStore();
        var result = serializer.ReadIntoStore(restored, readStream);

        Assert.NotNull(result.error);
        Assert.Contains("Cannot assign string to enum", result.error);
        Assert.Contains("MainHand", result.error);
        Assert.True(restored.GetEntityById(11).TryGetComponent(out EnumProbeComponent probe));
        Assert.Equal((RenamedSlotV2)0, probe.ActiveSlot);
    }

    [Fact]
    public void EntitySerializer_ComponentKeyAndSerialize_SurviveRelationRenames()
    {
        const string legacyRelationsJson = """
        [
          {
            "id": 1
          },
          {
            "id": 2,
            "components": {
              "inv.rename_link_comp": { "target_ref": 1 }
            }
          },
          {
            "id": 3,
            "components": {
              "inv.rename_link_rel": [ { "item_ref": 1, "rank": 4 } ]
            }
          },
          {
            "id": 4,
            "components": {
              "inv.rename_val_rel": [ { "code": "herb", "qty": 7 } ]
            }
          }
        ]
        """;

        var serializer = new EntitySerializer();
        using var readStream = new MemoryStream(Encoding.UTF8.GetBytes(legacyRelationsJson));
        var restored = new EntityStore();
        var result = serializer.ReadIntoStore(restored, readStream);
        Assert.Null(result.error);

        var target = restored.GetEntityById(1);
        var eLinkComp = restored.GetEntityById(2);
        var eLinkRel = restored.GetEntityById(3);
        var eValRel = restored.GetEntityById(4);

        Assert.True(eLinkComp.TryGetComponent(out RenamedLinkCompV2 linkComp));
        Assert.Equal(target, linkComp.TargetEntity);

        var linkRels = eLinkRel.GetRelations<RenamedLinkRelV2>();
        Assert.Equal(1, linkRels.Length);
        Assert.Equal(target, linkRels[0].TargetItem);
        Assert.Equal(4, linkRels[0].Priority);

        Assert.True(eValRel.TryGetRelation<RenamedValRelV2, string>("herb", out var valRel));
        Assert.Equal(7, valRel.Amount);

        using var writeStream = new MemoryStream();
        serializer.WriteStore(restored, writeStream);
        var writtenJson = Encoding.UTF8.GetString(writeStream.ToArray());
        Assert.Contains("\"inv.rename_link_comp\"", writtenJson);
        Assert.Contains("\"target_ref\":1", writtenJson);
        Assert.Contains("\"inv.rename_link_rel\"", writtenJson);
        Assert.Contains("\"item_ref\":1", writtenJson);
        Assert.Contains("\"rank\":4", writtenJson);
        Assert.Contains("\"inv.rename_val_rel\"", writtenJson);
        Assert.Contains("\"code\":\"herb\"", writtenJson);
        Assert.Contains("\"qty\":7", writtenJson);
        Assert.DoesNotContain("\"TargetEntity\"", writtenJson);
        Assert.DoesNotContain("\"TargetItem\"", writtenJson);
        Assert.DoesNotContain("\"KeyCode\"", writtenJson);
    }

    [Fact]
    public void EntitySerializer_LoadsFrozenPilotSaveV0Fixture_AndDocumentsNativeMultiRelationLoss()
    {
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "pilot-save-v0.json");
        Assert.True(File.Exists(fixturePath), $"No se encontró el fixture congelado en {fixturePath}");

        string fixtureJson = File.ReadAllText(fixturePath, Encoding.UTF8);
        Assert.Contains("\"inv.equipped_item_link\"", fixtureJson);
        Assert.Contains("\"inv.inventory_stack\"", fixtureJson);
        Assert.Contains("\"inv.character_stats\"", fixtureJson);
        Assert.Contains("\"inv.tag.backpack_item\"", fixtureJson);
        Assert.Contains("\"inv.tag.bank_item\"", fixtureJson);
        Assert.Contains("\"level\":5", fixtureJson);
        Assert.Contains("\"gold\":275", fixtureJson);
        Assert.Contains("\"MainHand\"", fixtureJson);

        var serializer = new EntitySerializer();
        using var fs = File.OpenRead(fixturePath);
        var restored = new EntityStore();
        var result = serializer.ReadIntoStore(restored, fs);
        Assert.Null(result.error);

        var guild = restored.GetEntityById(1);
        var hero = restored.GetEntityById(2);
        var ally = restored.GetEntityById(3);

        Assert.False(guild.IsNull);
        Assert.True(hero.Tags.Has<CharacterTag>());
        Assert.True(hero.Tags.Has<QuestBoundTag>());
        Assert.True(hero.TryGetComponent(out CharacterStats heroStats));
        Assert.Equal(275, heroStats.Gold);
        Assert.Equal(3, InventoryFactory.GetBackpackItems(hero).Count);
        Assert.Single(InventoryFactory.GetBankItems(hero));
        Assert.True(hero.TryGetComponent(out GuildMemberLink heroGuild));
        Assert.Equal(guild, heroGuild.Guild);

        // El fixture contiene ambos tipos de relación en hero; la carga nativa conserva EquippedItemLink (2)
        // pero pierde InventoryStackRelation (0) por el bug conocido de Friflo 3.6.0.
        // En Fase 2, el adaptador obligatorio de Runtime.Friflo deberá restaurar ambos en este mismo fixture.
        Assert.Equal(2, hero.GetRelations<EquippedItemLink>().Length);
        Assert.Equal(0, hero.GetRelations<InventoryStackRelation>().Length);

        // En ally (1 único tipo de relación), InventoryStackRelation sí carga completa.
        Assert.True(ally.TryGetRelation<InventoryStackRelation, string>("potion_small", out var allyPotions));
        Assert.Equal(2, allyPotions.Quantity);
        Assert.True(ally.TryGetRelation<InventoryStackRelation, string>("arrow_iron", out var allyArrows));
        Assert.Equal(12, allyArrows.Quantity);
    }

    [Fact]
    public void EntitySerializer_IRelation_KeyTypesDiagnostics()
    {
        var store = new EntityStore();
        var eString = store.CreateEntity();
        eString.AddRelation(new InventoryStackRelation { ItemCode = "potion_red", Quantity = 4 });

        var eInt = store.CreateEntity();
        eInt.AddRelation(new DiagnosticIntRelation { ItemId = 101, Quantity = 7 });

        var eEnum = store.CreateEntity();
        eEnum.AddRelation(new DiagnosticEnumRelation { Rarity = ItemRarity.Epic, Count = 3 });

        // Entidad con 2 tipos de relación distintos para documentar comportamiento de Friflo 3.6.0
        var eMulti = store.CreateEntity();
        var target = store.CreateEntity();
        eMulti.AddRelation(new EquippedItemLink { Item = target, Slot = EquipmentSlot.MainHand });
        eMulti.AddRelation(new InventoryStackRelation { ItemCode = "arrow_iron", Quantity = 10 });

        var serializer = new EntitySerializer();
        using var ms = new MemoryStream();
        serializer.WriteStore(store, ms);
        var json = Encoding.UTF8.GetString(ms.ToArray());

        Assert.Contains("\"inv.inventory_stack\"", json);
        Assert.Contains("\"inv.diag.int_rel\"", json);
        Assert.Contains("\"inv.diag.enum_rel\"", json);

        ms.Position = 0;
        var restored = new EntityStore();
        var result = serializer.ReadIntoStore(restored, ms);
        Assert.Null(result.error);

        Assert.True(restored.GetEntityById(eString.Id).TryGetRelation<InventoryStackRelation, string>("potion_red", out var sRel));
        Assert.Equal(4, sRel.Quantity);

        Assert.True(restored.GetEntityById(eInt.Id).TryGetRelation<DiagnosticIntRelation, int>(101, out var iRel));
        Assert.Equal(7, iRel.Quantity);

        Assert.True(restored.GetEntityById(eEnum.Id).TryGetRelation<DiagnosticEnumRelation, ItemRarity>(ItemRarity.Epic, out var enRel));
        Assert.Equal(3, enRel.Count);

        // Confirmación empírica de Friflo 3.6.0: en una entidad con >1 tipo de relación,
        // ReadIntoStore restaura el primer tipo de relación y descarta los siguientes.
        var restoredMulti = restored.GetEntityById(eMulti.Id);
        Assert.Equal(1, restoredMulti.GetRelations<EquippedItemLink>().Length);
        Assert.Equal(0, restoredMulti.GetRelations<InventoryStackRelation>().Length);
    }

    [Fact]
    public void EntitySchema_ExposesRegisteredComponentsAndTags()
    {
        var schema = EntityStore.GetEntitySchema();
        var components = new List<ComponentType>();
        foreach (var c in schema.Components)
        {
            if (c is not null) components.Add(c);
        }
        var tags = new List<TagType>();
        foreach (var t in schema.Tags)
        {
            if (t is not null) tags.Add(t);
        }

        Assert.Contains(components, c => c!.Type == typeof(CharacterStats) && c.ComponentKey == "inv.character_stats");
        Assert.Contains(components, c => c!.Type == typeof(EquippedItemLink) && c.ComponentKey == "inv.equipped_item_link");
        Assert.Contains(components, c => c!.Type == typeof(InventoryStackRelation) && c.ComponentKey == "inv.inventory_stack");
        Assert.Contains(tags, t => t!.Type == typeof(BackpackItemTag) && t.TagName == "inv.tag.backpack_item");
        Assert.Contains(tags, t => t!.Type == typeof(BankItemTag) && t.TagName == "inv.tag.bank_item");
    }

    [Fact]
    public void ManualLogic_TotalAttack_CarriedWeight_AndTransferGold()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", level: 5, maxWeight: 100, gold: 250);
        var ally = InventoryFactory.CreateCharacter(store, "c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);

        var torch = InventoryFactory.CreateItem(store, "i_torch", "Antorcha", ItemRarity.Common, weight: 2, value: 5);
        var sword = InventoryFactory.CreateEquipment(
            store, "eq_sword", "Espada", ItemRarity.Rare, weight: 6, value: 180,
            slot: EquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);
        var shield = InventoryFactory.CreateEquipment(
            store, "eq_shield", "Escudo", ItemRarity.Uncommon, weight: 8, value: 95,
            slot: EquipmentSlot.OffHand, attackBonus: 1, defenseBonus: 12);
        var bankIngot = InventoryFactory.CreateItem(store, "i_ingot", "Lingote", ItemRarity.Rare, weight: 30, value: 500);

        InventoryFactory.AddBackpackItem(hero, torch);
        InventoryFactory.AddBackpackItem(hero, sword);
        InventoryFactory.AddBackpackItem(hero, shield);
        InventoryFactory.AddBankItem(hero, bankIngot);

        InventoryFactory.EquipItem(hero, sword);
        InventoryFactory.EquipItem(hero, shield);

        Assert.Equal(19, InventoryLogic.CalculateTotalAttack(hero));
        Assert.Equal(16, InventoryLogic.CalculateCarriedWeight(hero));
        Assert.Equal(30, InventoryLogic.CalculateBankWeight(hero));

        Assert.False(InventoryLogic.TryTransferGold(hero, ally, 0));
        Assert.False(InventoryLogic.TryTransferGold(hero, ally, 999));
        Assert.True(InventoryLogic.TryTransferGold(hero, ally, 100));
        Assert.Equal(150, hero.GetComponent<CharacterStats>().Gold);
        Assert.Equal(150, ally.GetComponent<CharacterStats>().Gold);
    }
}
