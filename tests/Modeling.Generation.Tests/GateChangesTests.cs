using Friflo.Engine.ECS;
using EcsGen = Pilot.Inventory.EcsGenerated.Generated;
using OopGen = Pilot.Inventory.OopGenerated.Generated;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class GateChangesTests
{
    [Fact]
    public void Change1_QuestClassWithRequiredLevelOwnerAndReward_WorksInEcsAndOop()
    {
        // ECS
        var store = new EntityStore();
        var hero = EcsGen.InventoryFactory.CreateCharacter(store, "c_aria", "Aria", 5, 100, 50);
        var reward = EcsGen.InventoryFactory.CreateItem(store, "i_gem", "Gema", EcsGen.ItemRarity.Epic, 1, 500);
        var quest = EcsGen.InventoryFactory.CreateQuest(store, "q_dragon", "Cazar al dragón", requiredLevel: 10);

        Assert.Equal("q_dragon", quest.GetComponent<EcsGen.IdentityData>().Code);
        Assert.Equal(10, quest.GetComponent<EcsGen.QuestData>().RequiredLevel);
        Assert.False(EcsGen.InventoryFactory.TryGetQuestOwner(quest, out _));

        EcsGen.InventoryFactory.SetQuestOwner(quest, hero);
        EcsGen.InventoryFactory.SetQuestReward(quest, reward);

        Assert.True(EcsGen.InventoryFactory.TryGetQuestOwner(quest, out var ecsOwner));
        Assert.Equal(hero, ecsOwner);
        Assert.True(EcsGen.InventoryFactory.TryGetQuestReward(quest, out var ecsReward));
        Assert.Equal(reward, ecsReward);
        Assert.Throws<ArgumentException>(() => EcsGen.InventoryFactory.SetQuestOwner(quest, reward));

        // Roundtrip serialización ECS de Quest
        var serializer = EcsGen.InventorySerialization.CreateSerializer();
        string json = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        var restoredQuest = restored.GetEntityById(quest.Id);
        Assert.Equal(10, restoredQuest.GetComponent<EcsGen.QuestData>().RequiredLevel);
        Assert.True(EcsGen.InventoryFactory.TryGetQuestOwner(restoredQuest, out var rOwner));
        Assert.Equal(hero.Id, rOwner.Id);

        // OOP
        var ctx = new OopGen.InventoryContext();
        var oopHero = OopGen.InventoryFactory.CreateCharacter(ctx, "c_aria", "Aria", 5, 100, 50);
        var oopReward = OopGen.InventoryFactory.CreateItem(ctx, "i_gem", "Gema", OopGen.ItemRarity.Epic, 1, 500);
        var oopQuest = OopGen.InventoryFactory.CreateQuest(ctx, "q_dragon", "Cazar al dragón", requiredLevel: 10);

        Assert.Equal("q_dragon", oopQuest.Code);
        Assert.Equal(10, oopQuest.RequiredLevel);
        OopGen.InventoryFactory.SetQuestOwner(oopQuest, oopHero);
        OopGen.InventoryFactory.SetQuestReward(oopQuest, oopReward);
        Assert.Equal(oopHero, oopQuest.Owner);
        Assert.Equal(oopReward, oopQuest.Reward);
    }

    [Fact]
    public void Change3_QuickSlotsWithSlotIndexAndUniqueBy_WorksInEcsAndOop()
    {
        // ECS
        var store = new EntityStore();
        var hero = EcsGen.InventoryFactory.CreateCharacter(store, "c_aria", "Aria", 5, 100, 50);
        var torch = EcsGen.InventoryFactory.CreateItem(store, "i_torch", "Antorcha", EcsGen.ItemRarity.Common, 2, 5);
        var rope = EcsGen.InventoryFactory.CreateItem(store, "i_rope", "Cuerda", EcsGen.ItemRarity.Common, 3, 10);

        Assert.True(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, torch, slotIndex: 1));
        // Idempotente en el mismo slot
        Assert.True(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, torch, slotIndex: 1));
        // Rechaza otro objeto en el mismo SlotIndex (UniqueBy)
        Assert.False(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, rope, slotIndex: 1));
        Assert.Throws<InvalidOperationException>(() => EcsGen.InventoryFactory.AddCharacterQuickSlots(hero, rope, slotIndex: 1));
        // Rechaza mover silenciosamente el mismo objeto a otro SlotIndex (RejectIfLinkAttributesDiffer)
        Assert.False(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, torch, slotIndex: 2));
        // Permite otro objeto en slot libre
        Assert.True(EcsGen.InventoryFactory.TryAddCharacterQuickSlots(hero, rope, slotIndex: 2));
        Assert.Equal(2, EcsGen.InventoryFactory.GetCharacterQuickSlots(hero).Count);

        // Roundtrip serialización ECS con 3 relaciones simultáneas en hero (InventoryStacks + QuickSlots + EquippedItems si hay)
        var serializer = EcsGen.InventorySerialization.CreateSerializer();
        string json = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        var restoredHero = restored.GetEntityById(hero.Id);
        Assert.Equal(2, EcsGen.InventoryFactory.GetCharacterQuickSlots(restoredHero).Count);
        Assert.True(EcsGen.InventoryFactory.TryGetCharacterInventoryStacks(restoredHero, "potion_small", out var pot));
        Assert.Equal(2, pot.Quantity);

        // OOP
        var ctx = new OopGen.InventoryContext();
        var oopHero = OopGen.InventoryFactory.CreateCharacter(ctx, "c_aria", "Aria", 5, 100, 50);
        var oopTorch = OopGen.InventoryFactory.CreateItem(ctx, "i_torch", "Antorcha", OopGen.ItemRarity.Common, 2, 5);
        var oopRope = OopGen.InventoryFactory.CreateItem(ctx, "i_rope", "Cuerda", OopGen.ItemRarity.Common, 3, 10);

        Assert.True(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopTorch, slotIndex: 1));
        Assert.False(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopRope, slotIndex: 1));
        Assert.False(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopTorch, slotIndex: 2));
        Assert.True(OopGen.InventoryFactory.TryAddCharacterQuickSlots(oopHero, oopRope, slotIndex: 2));
        Assert.Equal(2, OopGen.InventoryFactory.GetCharacterQuickSlots(oopHero).Count);
    }

    [Fact]
    public void Change4_GuildMottoAndFounder_WorksInEcsAndOop_AndPilotSaveV0LoadsWithNullMotto()
    {
        // ECS
        var store = new EntityStore();
        var founder = EcsGen.InventoryFactory.CreateCharacter(store, "c_founder", "Alden", 10, 120, 500);
        var guild = EcsGen.InventoryFactory.CreateGuild(store, "g_watch", "Guardia", 30, "Siempre alerta");

        Assert.Equal("Siempre alerta", guild.GetComponent<EcsGen.GuildInfo>().Motto);
        Assert.False(EcsGen.InventoryFactory.TryGetGuildFounder(guild, out _));

        EcsGen.InventoryFactory.SetGuildFounder(guild, founder);
        Assert.True(EcsGen.InventoryFactory.TryGetGuildFounder(guild, out var ecsFounder));
        Assert.Equal(founder, ecsFounder);

        // Roundtrip serialización ECS de Guild.Motto + Guild.Founder
        var serializer = EcsGen.InventorySerialization.CreateSerializer();
        string json = serializer.WriteToString(store);
        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        var restoredGuild = restored.GetEntityById(guild.Id);
        Assert.Equal("Siempre alerta", restoredGuild.GetComponent<EcsGen.GuildInfo>().Motto);
        Assert.True(EcsGen.InventoryFactory.TryGetGuildFounder(restoredGuild, out var rFounder));
        Assert.Equal(founder.Id, rFounder.Id);

        // Verificar que pilot-save-v0.json carga con Motto == null y sin Founder
        string fixturePath = Path.Combine(AppContext.BaseDirectory, "Fixtures", "pilot-save-v0.json");
        var legacyStore = new EntityStore();
        using (var fs = File.OpenRead(fixturePath))
        {
            serializer.ReadIntoStore(legacyStore, fs);
        }
        var legacyGuild = legacyStore.GetEntityById(1);
        Assert.Null(legacyGuild.GetComponent<EcsGen.GuildInfo>().Motto);
        Assert.False(EcsGen.InventoryFactory.TryGetGuildFounder(legacyGuild, out _));

        // OOP
        var ctx = new OopGen.InventoryContext();
        var oopFounder = OopGen.InventoryFactory.CreateCharacter(ctx, "c_founder", "Alden", 10, 120, 500);
        var oopGuild = OopGen.InventoryFactory.CreateGuild(ctx, "g_watch", "Guardia", 30, "Siempre alerta");
        Assert.Equal("Siempre alerta", oopGuild.Motto);
        OopGen.InventoryFactory.SetGuildFounder(oopGuild, oopFounder);
        Assert.Equal(oopFounder, oopGuild.Founder);
    }
}
