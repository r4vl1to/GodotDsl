using Friflo.Engine.ECS;
using Pilot.Inventory.FunctionalTests;
using Pilot.Inventory.Generated;
using Pilot.Inventory.Manual;

namespace Pilot.Inventory.Tests;

internal sealed class ManualFrifloInventoryDriver : IInventoryDriver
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
        InventoryFactory.AddBackpackItem(GetEntity(character), GetEntity(item));

    public void AddBankItem(DomainId character, DomainId item) =>
        InventoryFactory.AddBankItem(GetEntity(character), GetEntity(item));

    public bool RemoveBackpackItem(DomainId character, DomainId item) =>
        InventoryFactory.RemoveBackpackItem(GetEntity(character), GetEntity(item));

    public bool RemoveBankItem(DomainId character, DomainId item) =>
        InventoryFactory.RemoveBankItem(GetEntity(character), GetEntity(item));

    public int GetContainedItemCount(DomainId character) => GetEntity(character).ChildEntities.Count;

    public IReadOnlyList<DomainId> GetBackpackItems(DomainId character)
    {
        var items = InventoryFactory.GetBackpackItems(GetEntity(character));
        var result = new DomainId[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            result[i] = new DomainId(items[i].Id);
        }
        return result;
    }

    public IReadOnlyList<DomainId> GetBankItems(DomainId character)
    {
        var items = InventoryFactory.GetBankItems(GetEntity(character));
        var result = new DomainId[items.Count];
        for (int i = 0; i < items.Count; i++)
        {
            result[i] = new DomainId(items[i].Id);
        }
        return result;
    }

    public bool IsInBackpack(DomainId item) => GetEntity(item).Tags.Has<BackpackItemTag>();

    public bool IsInBank(DomainId item) => GetEntity(item).Tags.Has<BankItemTag>();

    public DomainId? GetContainerOwner(DomainId item)
    {
        var parent = GetEntity(item).Parent;
        return parent.IsNull ? null : new DomainId(parent.Id);
    }

    public void SetGuild(DomainId character, DomainId guild) =>
        InventoryFactory.SetGuild(GetEntity(character), GetEntity(guild));

    public void ClearGuild(DomainId character) =>
        InventoryFactory.ClearGuild(GetEntity(character));

    public IReadOnlyList<DomainId> GetGuildMembers(DomainId guild)
    {
        var links = IndexExtensions.GetIncomingLinks<GuildMemberLink>(GetEntity(guild));
        var result = new DomainId[links.Count];
        for (int i = 0; i < links.Count; i++)
        {
            result[i] = new DomainId(links[i].Entity.Id);
        }
        return result;
    }

    public bool TryEquipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.TryEquipItem(GetEntity(character), GetEntity(equipment));

    public void EquipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.EquipItem(GetEntity(character), GetEntity(equipment));

    public bool UnequipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.UnequipItem(GetEntity(character), GetEntity(equipment));

    public IReadOnlyList<EquippedItemInfo> GetEquippedItems(DomainId character)
    {
        var links = GetEntity(character).GetRelations<EquippedItemLink>();
        var result = new EquippedItemInfo[links.Length];
        for (int i = 0; i < links.Length; i++)
        {
            result[i] = new EquippedItemInfo(new DomainId(links[i].Item.Id), FromSlot(links[i].Slot));
        }
        return result;
    }

    public IReadOnlyList<DomainId> GetEquipmentHolders(DomainId equipment)
    {
        var holders = RelationExtensions.GetIncomingLinks<EquippedItemLink>(GetEntity(equipment));
        var result = new DomainId[holders.Count];
        for (int i = 0; i < holders.Count; i++)
        {
            result[i] = new DomainId(holders[i].Entity.Id);
        }
        return result;
    }

    public void SetEquipmentSlot(DomainId equipment, DriverEquipmentSlot newSlot)
    {
        var entity = GetEntity(equipment);
        var updatedStats = entity.GetComponent<EquipmentStats>();
        updatedStats.Slot = ToSlot(newSlot);
        entity.AddComponent(updatedStats);
    }

    public void AddStack(DomainId character, string itemCode, int deltaQuantity) =>
        InventoryFactory.AddStack(GetEntity(character), itemCode, deltaQuantity);

    public bool TryGetStackQuantity(DomainId character, string itemCode, out int quantity)
    {
        if (GetEntity(character).TryGetRelation<InventoryStackRelation, string>(itemCode, out var rel))
        {
            quantity = rel.Quantity;
            return true;
        }

        quantity = 0;
        return false;
    }

    public void DeleteCharacterCascade(DomainId character) =>
        InventoryFactory.DeleteCharacterCascade(GetEntity(character));

    public int CalculateTotalAttack(DomainId character) =>
        InventoryLogic.CalculateTotalAttack(GetEntity(character));

    public int CalculateCarriedWeight(DomainId character) =>
        InventoryLogic.CalculateCarriedWeight(GetEntity(character));

    public int CalculateBankWeight(DomainId character) =>
        InventoryLogic.CalculateBankWeight(GetEntity(character));

    public bool TryTransferGold(DomainId fromCharacter, DomainId toCharacter, int amount) =>
        InventoryLogic.TryTransferGold(GetEntity(fromCharacter), GetEntity(toCharacter), amount);

    public int GetCharacterGold(DomainId character) =>
        GetEntity(character).GetComponent<CharacterStats>().Gold;

    private Entity GetEntity(DomainId id) => _store.GetEntityById(id.Value);

    private static ItemRarity ToRarity(DriverItemRarity rarity) => (ItemRarity)(int)rarity;

    private static EquipmentSlot ToSlot(DriverEquipmentSlot slot) => (EquipmentSlot)(int)slot;

    private static DriverEquipmentSlot FromSlot(EquipmentSlot slot) => (DriverEquipmentSlot)(int)slot;
}
