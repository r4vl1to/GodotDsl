using Friflo.Engine.ECS;
using Pilot.Inventory.EcsGenerated.Generated;
using Pilot.Inventory.EcsGenerated.Manual;
using Pilot.Inventory.FunctionalTests;

namespace Modeling.Generation.Tests;

internal sealed class GeneratedEcsInventoryDriver : IInventoryDriver
{
    private readonly EntityStore _store = new();

    public DomainId CreateGuild(string code, string displayName, int maxMembers) =>
        new(InventoryFactory.CreateGuild(_store, code, displayName, maxMembers).Id);

    public DomainId CreateCharacter(string code, string displayName, int level, int maxWeight, int gold) =>
        new(InventoryFactory.CreateCharacter(_store, code, displayName, level, maxWeight, gold).Id);

    public DomainId CreateItem(string code, string displayName, DriverItemRarity rarity, int weight, int value) =>
        new(InventoryFactory.CreateItem(_store, code, displayName, ToRarity(rarity), weight, value).Id);

    public DomainId CreateEquipment(
        string code,
        string displayName,
        DriverItemRarity rarity,
        int weight,
        int value,
        DriverEquipmentSlot slot,
        int attackBonus,
        int defenseBonus) =>
        new(InventoryFactory.CreateEquipment(
            _store, code, displayName, ToRarity(rarity), weight, value, ToSlot(slot), attackBonus, defenseBonus).Id);

    public bool IsAlive(DomainId id) => !GetEntity(id).IsNull;

    public bool IsCharacter(DomainId id) => GetEntity(id).Tags.Has<CharacterTag>();

    public bool IsItem(DomainId id) => GetEntity(id).Tags.Has<ItemTag>();

    public bool IsEquipment(DomainId id) => GetEntity(id).Tags.Has<EquipmentTag>();

    public void AddBackpackItem(DomainId character, DomainId item) =>
        InventoryFactory.AddCharacterBackpackItems(GetEntity(character), GetEntity(item));

    public void AddBankItem(DomainId character, DomainId item) =>
        InventoryFactory.AddCharacterBankItems(GetEntity(character), GetEntity(item));

    public bool RemoveBackpackItem(DomainId character, DomainId item) =>
        InventoryFactory.RemoveCharacterBackpackItems(GetEntity(character), GetEntity(item));

    public bool RemoveBankItem(DomainId character, DomainId item) =>
        InventoryFactory.RemoveCharacterBankItems(GetEntity(character), GetEntity(item));

    public int GetContainedItemCount(DomainId character) => GetEntity(character).ChildEntities.Count;

    public IReadOnlyList<DomainId> GetBackpackItems(DomainId character) =>
        InventoryFactory.GetCharacterBackpackItems(GetEntity(character)).Select(e => new DomainId(e.Id)).ToList();

    public IReadOnlyList<DomainId> GetBankItems(DomainId character) =>
        InventoryFactory.GetCharacterBankItems(GetEntity(character)).Select(e => new DomainId(e.Id)).ToList();

    public bool IsInBackpack(DomainId item) => GetEntity(item).Tags.Has<BackpackItemTag>();

    public bool IsInBank(DomainId item) => GetEntity(item).Tags.Has<BankItemTag>();

    public DomainId? GetContainerOwner(DomainId item)
    {
        var parent = GetEntity(item).Parent;
        return parent.IsNull ? null : new DomainId(parent.Id);
    }

    public void SetGuild(DomainId character, DomainId guild) =>
        InventoryFactory.SetCharacterGuild(GetEntity(character), GetEntity(guild));

    public void ClearGuild(DomainId character) =>
        InventoryFactory.ClearCharacterGuild(GetEntity(character));

    public IReadOnlyList<DomainId> GetGuildMembers(DomainId guild) =>
        InventoryFactory.GetGuildMembers(GetEntity(guild)).Select(e => new DomainId(e.Id)).ToList();

    public bool TryEquipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.TryAddCharacterEquippedItems(GetEntity(character), GetEntity(equipment));

    public void EquipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.AddCharacterEquippedItems(GetEntity(character), GetEntity(equipment));

    public bool UnequipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.RemoveCharacterEquippedItems(GetEntity(character), GetEntity(equipment));

    public IReadOnlyList<EquippedItemInfo> GetEquippedItems(DomainId character) =>
        InventoryFactory.GetCharacterEquippedItems(GetEntity(character))
            .Select(link => new EquippedItemInfo(new DomainId(link.Target.Id), FromSlot(link.Slot)))
            .ToList();

    public IReadOnlyList<DomainId> GetEquipmentHolders(DomainId equipment) =>
        InventoryFactory.GetCharacterEquippedItemsHolders(GetEntity(equipment))
            .Select(e => new DomainId(e.Id))
            .ToList();

    public void SetEquipmentSlot(DomainId equipment, DriverEquipmentSlot newSlot)
    {
        var entity = GetEntity(equipment);
        var stats = entity.GetComponent<EquipmentStats>();
        stats.Slot = ToSlot(newSlot);
        InventoryFactory.SetEquipmentStats(entity, in stats);
    }

    public void AddStack(DomainId character, string itemCode, int deltaQuantity) =>
        InventoryLogic.AddStack(GetEntity(character), itemCode, deltaQuantity);

    public bool TryGetStackQuantity(DomainId character, string itemCode, out int quantity)
    {
        if (InventoryFactory.TryGetCharacterInventoryStacks(GetEntity(character), itemCode, out var rel))
        {
            quantity = rel.Quantity;
            return true;
        }

        quantity = 0;
        return false;
    }

    public void DeleteCharacterCascade(DomainId character) =>
        InventoryFactory.DeleteCharacter(GetEntity(character));

    public int CalculateTotalAttack(DomainId character) =>
        InventoryLogic.CalculateTotalAttack(GetEntity(character));

    public int CalculateCarriedWeight(DomainId character) =>
        InventoryLogic.CalculateCarriedWeight(GetEntity(character));

    public int CalculateBankWeight(DomainId character) =>
        InventoryLogic.CalculateBankWeight(GetEntity(character));

    public bool TryTransferGold(DomainId fromCharacter, DomainId toCharacter, int amount) =>
        InventoryLogic.TryTransferGold(GetEntity(fromCharacter), GetEntity(toCharacter), amount);

    public int GetCharacterGold(DomainId character) =>
        GetEntity(character).GetComponent<CharacterStats>().Coins;

    private Entity GetEntity(DomainId id) => _store.GetEntityById(id.Value);

    private static ItemRarity ToRarity(DriverItemRarity rarity) => (ItemRarity)(int)rarity;

    private static EquipmentSlot ToSlot(DriverEquipmentSlot slot) => (EquipmentSlot)(int)slot;

    private static DriverEquipmentSlot FromSlot(EquipmentSlot slot) => (DriverEquipmentSlot)(int)slot;
}
