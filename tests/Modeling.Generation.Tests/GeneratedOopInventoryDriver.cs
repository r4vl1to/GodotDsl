using Pilot.Inventory.FunctionalTests;
using Pilot.Inventory.OopGenerated.Generated;
using Pilot.Inventory.OopGenerated.Manual;

namespace Modeling.Generation.Tests;

internal sealed class GeneratedOopInventoryDriver : IInventoryDriver
{
    private readonly InventoryContext _context = new();

    public DomainId CreateGuild(string code, string displayName, int maxMembers) =>
        new(InventoryFactory.CreateGuild(_context, code, displayName, maxMembers).Id);

    public DomainId CreateCharacter(string code, string displayName, int level, int maxWeight, int gold) =>
        new(InventoryFactory.CreateCharacter(_context, code, displayName, level, maxWeight, gold).Id);

    public DomainId CreateItem(string code, string displayName, DriverItemRarity rarity, int weight, int value) =>
        new(InventoryFactory.CreateItem(_context, code, displayName, ToRarity(rarity), weight, value).Id);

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
            _context, code, displayName, ToRarity(rarity), weight, value, ToSlot(slot), attackBonus, defenseBonus).Id);

    public bool IsAlive(DomainId id) => _context.TryGetObject(id.Value, out _);

    public bool IsCharacter(DomainId id) => _context.TryGetObject(id.Value, out var obj) && obj is Character;

    public bool IsItem(DomainId id) => _context.TryGetObject(id.Value, out var obj) && obj is Item;

    public bool IsEquipment(DomainId id) => _context.TryGetObject(id.Value, out var obj) && obj is Equipment;

    public void AddBackpackItem(DomainId character, DomainId item) =>
        InventoryFactory.AddCharacterBackpackItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Item>(item.Value, nameof(item), "Item"));

    public void AddBankItem(DomainId character, DomainId item) =>
        InventoryFactory.AddCharacterBankItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Item>(item.Value, nameof(item), "Item"));

    public bool RemoveBackpackItem(DomainId character, DomainId item) =>
        InventoryFactory.RemoveCharacterBackpackItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Item>(item.Value, nameof(item), "Item"));

    public bool RemoveBankItem(DomainId character, DomainId item) =>
        InventoryFactory.RemoveCharacterBankItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Item>(item.Value, nameof(item), "Item"));

    public int GetContainedItemCount(DomainId character)
    {
        var ch = _context.GetRequired<Character>(character.Value, nameof(character), "Character");
        return ch.BackpackItems.Count + ch.BankItems.Count;
    }

    public IReadOnlyList<DomainId> GetBackpackItems(DomainId character) =>
        InventoryFactory.GetCharacterBackpackItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"))
            .Select(i => new DomainId(i.Id))
            .ToList();

    public IReadOnlyList<DomainId> GetBankItems(DomainId character) =>
        InventoryFactory.GetCharacterBankItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"))
            .Select(i => new DomainId(i.Id))
            .ToList();

    public bool IsInBackpack(DomainId item) =>
        _context.GetRequired<Item>(item.Value, nameof(item), "Item").ContainmentTag == "BackpackItemTag";

    public bool IsInBank(DomainId item) =>
        _context.GetRequired<Item>(item.Value, nameof(item), "Item").ContainmentTag == "BankItemTag";

    public DomainId? GetContainerOwner(DomainId item)
    {
        var owner = _context.GetRequired<Item>(item.Value, nameof(item), "Item").ContainerOwner;
        return owner is null ? null : new DomainId(owner.Id);
    }

    public void SetGuild(DomainId character, DomainId guild) =>
        InventoryFactory.SetCharacterGuild(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Guild>(guild.Value, nameof(guild), "Guild"));

    public void ClearGuild(DomainId character) =>
        InventoryFactory.ClearCharacterGuild(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"));

    public IReadOnlyList<DomainId> GetGuildMembers(DomainId guild) =>
        InventoryFactory.GetGuildMembers(
            _context.GetRequired<Guild>(guild.Value, nameof(guild), "Guild"))
            .Select(c => new DomainId(c.Id))
            .ToList();

    public bool TryEquipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.TryAddCharacterEquippedItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Equipment>(equipment.Value, nameof(equipment), "Equipment"));

    public void EquipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.AddCharacterEquippedItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Equipment>(equipment.Value, nameof(equipment), "Equipment"));

    public bool UnequipItem(DomainId character, DomainId equipment) =>
        InventoryFactory.RemoveCharacterEquippedItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            _context.GetRequired<Equipment>(equipment.Value, nameof(equipment), "Equipment"));

    public IReadOnlyList<EquippedItemInfo> GetEquippedItems(DomainId character) =>
        InventoryFactory.GetCharacterEquippedItems(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"))
            .Select(link => new EquippedItemInfo(new DomainId(link.Target.Id), FromSlot(link.Slot)))
            .ToList();

    public IReadOnlyList<DomainId> GetEquipmentHolders(DomainId equipment) =>
        InventoryFactory.GetCharacterEquippedItemsHolders(
            _context.GetRequired<Equipment>(equipment.Value, nameof(equipment), "Equipment"))
            .Select(c => new DomainId(c.Id))
            .ToList();

    public void SetEquipmentSlot(DomainId equipment, DriverEquipmentSlot newSlot)
    {
        var eq = _context.GetRequired<Equipment>(equipment.Value, nameof(equipment), "Equipment");
        eq.Slot = ToSlot(newSlot);
    }

    public void AddStack(DomainId character, string itemCode, int deltaQuantity) =>
        InventoryLogic.AddStack(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"),
            itemCode,
            deltaQuantity);

    public bool TryGetStackQuantity(DomainId character, string itemCode, out int quantity)
    {
        var ch = _context.GetRequired<Character>(character.Value, nameof(character), "Character");
        if (InventoryFactory.TryGetCharacterInventoryStacks(ch, itemCode, out var entry))
        {
            quantity = entry.Quantity;
            return true;
        }

        quantity = 0;
        return false;
    }

    public void DeleteCharacterCascade(DomainId character) =>
        InventoryFactory.DeleteCharacter(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"));

    public int CalculateTotalAttack(DomainId character) =>
        InventoryLogic.CalculateTotalAttack(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"));

    public int CalculateCarriedWeight(DomainId character) =>
        InventoryLogic.CalculateCarriedWeight(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"));

    public int CalculateBankWeight(DomainId character) =>
        InventoryLogic.CalculateBankWeight(
            _context.GetRequired<Character>(character.Value, nameof(character), "Character"));

    public bool TryTransferGold(DomainId fromCharacter, DomainId toCharacter, int amount) =>
        InventoryLogic.TryTransferGold(
            _context.GetRequired<Character>(fromCharacter.Value, nameof(fromCharacter), "Character"),
            _context.GetRequired<Character>(toCharacter.Value, nameof(toCharacter), "Character"),
            amount);

    public int GetCharacterGold(DomainId character) =>
        _context.GetRequired<Character>(character.Value, nameof(character), "Character").Coins;

    private static ItemRarity ToRarity(DriverItemRarity rarity) => (ItemRarity)(int)rarity;

    private static EquipmentSlot ToSlot(DriverEquipmentSlot slot) => (EquipmentSlot)(int)slot;

    private static DriverEquipmentSlot FromSlot(EquipmentSlot slot) => (DriverEquipmentSlot)(int)slot;
}
