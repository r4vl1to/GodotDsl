using Friflo.Engine.ECS;
using Pilot.Inventory.EcsGenerated.Generated;
using Pilot.Inventory.EcsGenerated.Manual;
using Runtime.Friflo.Diagnostics;
using Xunit;

namespace Modeling.Generation.Tests;

public sealed class GeneratedEcsSerializationTests
{
    private static string GetPilotSaveV0Path() =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "pilot-save-v0.json");

    [Fact]
    public void GeneratedSerializer_LoadsFrozenPilotSaveV0_WithAllRelationsAndEnums()
    {
        var serializer = InventorySerialization.CreateSerializer();
        var store = new EntityStore();

        using (var fs = File.OpenRead(GetPilotSaveV0Path()))
        {
            serializer.ReadIntoStore(store, fs);
        }

        Assert.Equal(8, store.Count);

        var guild = store.GetEntityById(1);
        var hero = store.GetEntityById(2);
        var ally = store.GetEntityById(3);
        var sword = store.GetEntityById(5);
        var shield = store.GetEntityById(6);

        Assert.True(InventoryFactory.HasQuestBound(hero));
        Assert.False(InventoryFactory.HasQuestBound(ally));
        Assert.Equal(275, hero.GetComponent<CharacterStats>().Coins);
        Assert.True(InventoryFactory.TryGetCharacterGuild(hero, out var heroGuild));
        Assert.Equal(guild, heroGuild);
        Assert.Equal(2, InventoryFactory.GetGuildMembers(guild).Count);

        Assert.Equal(3, InventoryFactory.GetCharacterBackpackItems(hero).Count);
        Assert.Single(InventoryFactory.GetCharacterBankItems(hero));

        // Ambas relaciones restauradas simultáneamente en hero
        var equipped = InventoryFactory.GetCharacterEquippedItems(hero);
        Assert.Equal(2, equipped.Count);
        Assert.Contains(equipped, e => e.Target == sword && e.Slot == EquipmentSlot.MainHand);
        Assert.Contains(equipped, e => e.Target == shield && e.Slot == EquipmentSlot.OffHand);

        Assert.True(InventoryFactory.TryGetCharacterInventoryStacks(hero, "potion_small", out var potions));
        Assert.Equal(2, potions.Quantity);
        Assert.True(InventoryFactory.TryGetCharacterInventoryStacks(hero, "arrow_iron", out var arrows));
        Assert.Equal(20, arrows.Quantity);

        Assert.Equal(19, InventoryLogic.CalculateTotalAttack(hero));
        Assert.Equal(16, InventoryLogic.CalculateCarriedWeight(hero));
        Assert.Equal(25, InventoryLogic.CalculateBankWeight(hero));

        // Roundtrip emite serializationKey canónicas y vuelve a cargar íntegro
        string json = serializer.WriteToString(store);
        Assert.Contains("\"slot\": \"main_hand\"", json);
        Assert.Contains("\"rarity\": \"rare\"", json);
        Assert.DoesNotContain("\"MainHand\"", json);

        var restored = new EntityStore();
        serializer.ReadIntoStore(restored, json);
        Assert.Equal(8, restored.Count);
        Assert.Equal(2, InventoryFactory.GetCharacterEquippedItems(restored.GetEntityById(2)).Count);
        Assert.Equal(2, InventoryFactory.GetCharacterInventoryStacks(restored.GetEntityById(2)).Count);
    }

    [Fact]
    public void GeneratedMarkerAndDeleteHelpers_ValidateTagsAndUseManagedDeleteScope()
    {
        var store = new EntityStore();
        var hero = InventoryFactory.CreateCharacter(store, "c_aria", "Aria", 5, 100, 50);
        var torch = InventoryFactory.CreateItem(store, "i_torch", "Antorcha", ItemRarity.Common, 2, 5);
        var rawEntity = store.CreateEntity();

        InventoryFactory.AddQuestBound(hero);
        Assert.True(InventoryFactory.HasQuestBound(hero));
        InventoryFactory.RemoveQuestBound(hero);
        Assert.False(InventoryFactory.HasQuestBound(hero));

        // QuestBound solo aplica a Character, rechaza Item
        Assert.Throws<ArgumentException>(() => InventoryFactory.AddQuestBound(torch));

        InventoryFactory.AddCharacterBackpackItems(hero, torch);

        int unmanagedDeletes = 0;
        using var guard = ManagedDeleteGuard.Attach(store, _ => unmanagedDeletes++);

        // DeleteCharacter usa ManagedDeleteScope -> 0 avisos
        InventoryFactory.DeleteCharacter(hero);
        Assert.True(hero.IsNull);
        Assert.True(torch.IsNull);
        Assert.Equal(0, unmanagedDeletes);

        // Borrado directo fuera de helper -> 1 aviso
        rawEntity.DeleteEntity();
        Assert.Equal(1, unmanagedDeletes);
    }
}
