namespace Pilot.Inventory.FunctionalTests;

/// <summary>Opaque domain handle completely decoupled from ECS/OOP runtime types.</summary>
public readonly record struct DomainId(int Value);

public enum DriverItemRarity
{
    Common = 0,
    Uncommon = 1,
    Rare = 2,
    Epic = 3,
    Legendary = 4
}

public enum DriverEquipmentSlot
{
    Head = 0,
    Chest = 1,
    MainHand = 2,
    OffHand = 3,
    Ring = 4
}

public readonly record struct EquippedItemInfo(DomainId Item, DriverEquipmentSlot Slot);

/// <summary>
/// Architecture-agnostic facade for the shared functional inventory test suite.
/// Implemented by the manual Friflo pilot, the generated Friflo ECS variant, and the minimal OOP variant.
/// </summary>
public interface IInventoryDriver
{
    DomainId CreateGuild(string code, string displayName, int maxMembers);

    DomainId CreateCharacter(string code, string displayName, int level, int maxWeight, int gold);

    DomainId CreateItem(string code, string displayName, DriverItemRarity rarity, int weight, int value);

    DomainId CreateEquipment(
        string code,
        string displayName,
        DriverItemRarity rarity,
        int weight,
        int value,
        DriverEquipmentSlot slot,
        int attackBonus,
        int defenseBonus);

    bool IsAlive(DomainId id);

    bool IsCharacter(DomainId id);

    bool IsItem(DomainId id);

    bool IsEquipment(DomainId id);

    void AddBackpackItem(DomainId character, DomainId item);

    void AddBankItem(DomainId character, DomainId item);

    bool RemoveBackpackItem(DomainId character, DomainId item);

    bool RemoveBankItem(DomainId character, DomainId item);

    int GetContainedItemCount(DomainId character);

    IReadOnlyList<DomainId> GetBackpackItems(DomainId character);

    IReadOnlyList<DomainId> GetBankItems(DomainId character);

    bool IsInBackpack(DomainId item);

    bool IsInBank(DomainId item);

    DomainId? GetContainerOwner(DomainId item);

    void SetGuild(DomainId character, DomainId guild);

    void ClearGuild(DomainId character);

    IReadOnlyList<DomainId> GetGuildMembers(DomainId guild);

    bool TryEquipItem(DomainId character, DomainId equipment);

    void EquipItem(DomainId character, DomainId equipment);

    bool UnequipItem(DomainId character, DomainId equipment);

    IReadOnlyList<EquippedItemInfo> GetEquippedItems(DomainId character);

    IReadOnlyList<DomainId> GetEquipmentHolders(DomainId equipment);

    void SetEquipmentSlot(DomainId equipment, DriverEquipmentSlot newSlot);

    void AddStack(DomainId character, string itemCode, int deltaQuantity);

    bool TryGetStackQuantity(DomainId character, string itemCode, out int quantity);

    void DeleteCharacterCascade(DomainId character);

    int CalculateTotalAttack(DomainId character);

    int CalculateCarriedWeight(DomainId character);

    int CalculateBankWeight(DomainId character);

    bool TryTransferGold(DomainId fromCharacter, DomainId toCharacter, int amount);

    int GetCharacterGold(DomainId character);
}
