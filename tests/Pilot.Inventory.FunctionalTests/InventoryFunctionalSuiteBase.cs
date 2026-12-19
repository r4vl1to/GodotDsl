using Xunit;

namespace Pilot.Inventory.FunctionalTests;

/// <summary>
/// Shared architecture-agnostic functional suite covering all 11 domain functional tests of the inventory pilot.
/// </summary>
public abstract class InventoryFunctionalSuiteBase
{
    protected abstract IInventoryDriver CreateDriver();

    [Fact]
    public void CreateEntities_CompositionInheritance_AndPartialHook()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 250);
        var sword = driver.CreateEquipment(
            "eq_sword", "Espada", DriverItemRarity.Rare, weight: 6, value: 180,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        Assert.True(driver.IsCharacter(hero));
        Assert.True(driver.IsItem(sword));
        Assert.True(driver.IsEquipment(sword));
        Assert.True(driver.TryGetStackQuantity(hero, "potion_small", out int starterPotions));
        Assert.Equal(2, starterPotions);
    }

    [Fact]
    public void Containment_BackpackAndBankTags_AreSeparated_AndWeightCountsOnlyBackpack()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 1, maxWeight: 100, gold: 0);
        var torch = driver.CreateItem("i_torch", "Antorcha", DriverItemRarity.Common, weight: 2, value: 5);
        var sword = driver.CreateEquipment(
            "eq_sword", "Espada", DriverItemRarity.Common, weight: 6, value: 20,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 5, defenseBonus: 0);
        var ingot = driver.CreateItem("i_ingot", "Lingote", DriverItemRarity.Rare, weight: 25, value: 300);

        driver.AddBackpackItem(hero, torch);
        driver.AddBackpackItem(hero, sword);
        driver.AddBankItem(hero, ingot);

        Assert.Equal(3, driver.GetContainedItemCount(hero));
        Assert.Equal(2, driver.GetBackpackItems(hero).Count);
        Assert.Single(driver.GetBankItems(hero));
        Assert.Equal(8, driver.CalculateCarriedWeight(hero));
        Assert.Equal(25, driver.CalculateBankWeight(hero));

        // Mover de banco a mochila actualiza la ubicación de contención de forma exclusiva
        driver.AddBackpackItem(hero, ingot);
        Assert.Equal(3, driver.GetBackpackItems(hero).Count);
        Assert.Empty(driver.GetBankItems(hero));
        Assert.True(driver.IsInBackpack(ingot));
        Assert.False(driver.IsInBank(ingot));
        Assert.Equal(33, driver.CalculateCarriedWeight(hero));
    }

    [Fact]
    public void DeleteCharacterCascade_DeletesContainedItems_PreservesGuildAndUpdatesIncomingLinks()
    {
        var driver = CreateDriver();
        var guild = driver.CreateGuild("g_rangers", "Rangers", maxMembers: 50);
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = driver.CreateCharacter("c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);

        driver.SetGuild(hero, guild);
        driver.SetGuild(ally, guild);

        var bagItem = driver.CreateItem("i_rope", "Cuerda", DriverItemRarity.Common, weight: 3, value: 5);
        var bankItem = driver.CreateItem("i_gem", "Gema", DriverItemRarity.Epic, weight: 1, value: 500);
        driver.AddBackpackItem(hero, bagItem);
        driver.AddBankItem(hero, bankItem);

        Assert.Equal(2, driver.GetGuildMembers(guild).Count);

        driver.DeleteCharacterCascade(hero);

        Assert.False(driver.IsAlive(hero));
        Assert.False(driver.IsAlive(bagItem));
        Assert.False(driver.IsAlive(bankItem));
        Assert.True(driver.IsAlive(guild));
        Assert.True(driver.IsAlive(ally));

        var remainingMembers = driver.GetGuildMembers(guild);
        Assert.Single(remainingMembers);
        Assert.Equal(ally, remainingMembers[0]);
    }

    [Fact]
    public void GuildLink_ILinkComponent_AndIncomingLinks()
    {
        var driver = CreateDriver();
        var guild = driver.CreateGuild("g_rangers", "Rangers", maxMembers: 50);
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = driver.CreateCharacter("c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);

        driver.SetGuild(hero, guild);
        driver.SetGuild(ally, guild);

        var members = driver.GetGuildMembers(guild);
        Assert.Equal(2, members.Count);

        driver.ClearGuild(ally);
        Assert.Single(driver.GetGuildMembers(guild));
    }

    [Fact]
    public void EquipItem_ILinkRelation_IncomingLinks_AndUniqueSlotValidation()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var sword = driver.CreateEquipment(
            "eq_sword", "Espada", DriverItemRarity.Rare, weight: 6, value: 180,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);
        var axe = driver.CreateEquipment(
            "eq_axe", "Hacha", DriverItemRarity.Common, weight: 7, value: 100,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 14, defenseBonus: 0);
        var shield = driver.CreateEquipment(
            "eq_shield", "Escudo", DriverItemRarity.Uncommon, weight: 8, value: 95,
            slot: DriverEquipmentSlot.OffHand, attackBonus: 1, defenseBonus: 12);

        driver.AddBackpackItem(hero, sword);
        driver.AddBackpackItem(hero, axe);
        driver.AddBackpackItem(hero, shield);
        driver.EquipItem(hero, sword);
        driver.EquipItem(hero, shield);

        Assert.Equal(2, driver.GetEquippedItems(hero).Count);
        var swordHolders = driver.GetEquipmentHolders(sword);
        Assert.Single(swordHolders);
        Assert.Equal(hero, swordHolders[0]);

        // No permite equipar otro objeto en el mismo slot MainHand
        Assert.False(driver.TryEquipItem(hero, axe));
        Assert.Throws<InvalidOperationException>(() => driver.EquipItem(hero, axe));

        // Re-equipar el mismo objeto en su slot es idempotente
        Assert.True(driver.TryEquipItem(hero, sword));

        // Tras desequipar, permite equipar el reemplazo
        Assert.True(driver.UnequipItem(hero, sword));
        Assert.True(driver.TryEquipItem(hero, axe));
        Assert.Equal(2, driver.GetEquippedItems(hero).Count);
    }

    [Fact]
    public void EquipItem_RejectsSilentSlotMove_WhenAlreadyEquippedItemChangesSlot()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var sword = driver.CreateEquipment(
            "eq_sword", "Espada", DriverItemRarity.Rare, weight: 6, value: 180,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        driver.AddBackpackItem(hero, sword);
        driver.EquipItem(hero, sword);

        driver.SetEquipmentSlot(sword, DriverEquipmentSlot.OffHand);

        Assert.False(driver.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => driver.EquipItem(hero, sword));

        // La relación original no fue sobreescrita silenciosamente
        var links = driver.GetEquippedItems(hero);
        Assert.Single(links);
        Assert.Equal(DriverEquipmentSlot.MainHand, links[0].Slot);

        // Tras desequipar explícitamente, sí puede equiparse en el nuevo slot
        Assert.True(driver.UnequipItem(hero, sword));
        Assert.True(driver.TryEquipItem(hero, sword));
        Assert.Equal(DriverEquipmentSlot.OffHand, driver.GetEquippedItems(hero)[0].Slot);
    }

    [Fact]
    public void EquipItem_RequiresItemInOwnBackpack_RejectsUnownedBankOrOtherOwner()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = driver.CreateCharacter("c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);
        var sword = driver.CreateEquipment(
            "eq_sword", "Espada", DriverItemRarity.Rare, weight: 6, value: 180,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        // Sin dueño: rechazado
        Assert.False(driver.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => driver.EquipItem(hero, sword));

        // En el banco propio: rechazado
        driver.AddBankItem(hero, sword);
        Assert.False(driver.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => driver.EquipItem(hero, sword));

        // En la mochila de otro personaje: rechazado
        driver.AddBackpackItem(ally, sword);
        Assert.False(driver.TryEquipItem(hero, sword));
        Assert.Throws<InvalidOperationException>(() => driver.EquipItem(hero, sword));

        // En la mochila del propio personaje: permitido
        driver.AddBackpackItem(hero, sword);
        Assert.True(driver.TryEquipItem(hero, sword));
    }

    [Fact]
    public void ContainmentMove_UnequipsOnOwnerChangeOrBank_ButPreservesEquipOnSameOwnerBackpack()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var ally = driver.CreateCharacter("c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);
        var sword = driver.CreateEquipment(
            "eq_sword", "Espada", DriverItemRarity.Rare, weight: 6, value: 180,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);

        driver.AddBackpackItem(hero, sword);
        driver.EquipItem(hero, sword);

        // Repetir AddBackpackItem sobre el mismo personaje NO debe desequiparlo
        driver.AddBackpackItem(hero, sword);
        Assert.Single(driver.GetEquippedItems(hero));

        // Mover al banco lo desequipa
        driver.AddBankItem(hero, sword);
        Assert.Empty(driver.GetEquippedItems(hero));
        Assert.Empty(driver.GetEquipmentHolders(sword));

        // Reequipar en mochila propia y mover a la mochila de otro personaje lo desequipa del anterior
        driver.AddBackpackItem(hero, sword);
        driver.EquipItem(hero, sword);
        driver.AddBackpackItem(ally, sword);

        Assert.Empty(driver.GetEquippedItems(hero));
        Assert.Equal(ally, driver.GetContainerOwner(sword));
        Assert.True(driver.IsInBackpack(sword));
    }

    [Fact]
    public void FactoryHelpers_ValidateEntityClassTags_RejectWrongEntityType()
    {
        var driver = CreateDriver();
        var guild = driver.CreateGuild("g_rangers", "Rangers", maxMembers: 50);
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 100);
        var torch = driver.CreateItem("i_torch", "Antorcha", DriverItemRarity.Common, weight: 2, value: 5);

        Assert.Throws<ArgumentException>(() => driver.AddBackpackItem(hero, guild));
        Assert.Throws<ArgumentException>(() => driver.AddBackpackItem(torch, torch));
        Assert.Throws<ArgumentException>(() => driver.TryEquipItem(hero, torch));
        Assert.Throws<ArgumentException>(() => driver.SetGuild(torch, guild));
        Assert.Throws<ArgumentException>(() => driver.SetGuild(hero, hero));
    }

    [Fact]
    public void InventoryStacks_IRelation_AccumulatesAndRemovesAtZero()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 1, maxWeight: 100, gold: 0);

        driver.AddStack(hero, "arrow_iron", 15);
        driver.AddStack(hero, "arrow_iron", 5);
        Assert.True(driver.TryGetStackQuantity(hero, "arrow_iron", out int arrows));
        Assert.Equal(20, arrows);

        driver.AddStack(hero, "arrow_iron", -20);
        Assert.False(driver.TryGetStackQuantity(hero, "arrow_iron", out _));
    }

    [Fact]
    public void ManualLogic_TotalAttack_CarriedWeight_AndTransferGold()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("c_aria", "Aria", level: 5, maxWeight: 100, gold: 250);
        var ally = driver.CreateCharacter("c_bram", "Bram", level: 3, maxWeight: 80, gold: 50);

        var torch = driver.CreateItem("i_torch", "Antorcha", DriverItemRarity.Common, weight: 2, value: 5);
        var sword = driver.CreateEquipment(
            "eq_sword", "Espada", DriverItemRarity.Rare, weight: 6, value: 180,
            slot: DriverEquipmentSlot.MainHand, attackBonus: 18, defenseBonus: 2);
        var shield = driver.CreateEquipment(
            "eq_shield", "Escudo", DriverItemRarity.Uncommon, weight: 8, value: 95,
            slot: DriverEquipmentSlot.OffHand, attackBonus: 1, defenseBonus: 12);
        var bankIngot = driver.CreateItem("i_ingot", "Lingote", DriverItemRarity.Rare, weight: 30, value: 500);

        driver.AddBackpackItem(hero, torch);
        driver.AddBackpackItem(hero, sword);
        driver.AddBackpackItem(hero, shield);
        driver.AddBankItem(hero, bankIngot);

        driver.EquipItem(hero, sword);
        driver.EquipItem(hero, shield);

        Assert.Equal(19, driver.CalculateTotalAttack(hero));
        Assert.Equal(16, driver.CalculateCarriedWeight(hero));
        Assert.Equal(30, driver.CalculateBankWeight(hero));

        Assert.False(driver.TryTransferGold(hero, ally, 0));
        Assert.False(driver.TryTransferGold(hero, ally, 999));
        Assert.True(driver.TryTransferGold(hero, ally, 100));
        Assert.Equal(150, driver.GetCharacterGold(hero));
        Assert.Equal(150, driver.GetCharacterGold(ally));
    }

    [Fact]
    public void RemoveBackpackItem_DetachesWithoutDeleting_ClearsContainmentAndUnequipsEquipment()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("hero", "Ariadna", 10, 100, 100);
        var ally = driver.CreateCharacter("ally", "Borin", 8, 100, 50);
        var sword = driver.CreateEquipment("sword_1", "Espada", DriverItemRarity.Rare, 8, 50, DriverEquipmentSlot.MainHand, 12, 0);

        driver.AddBackpackItem(hero, sword);
        driver.EquipItem(hero, sword);
        Assert.Single(driver.GetEquippedItems(hero));
        Assert.Equal(12, driver.CalculateTotalAttack(hero));
        Assert.Equal(8, driver.CalculateCarriedWeight(hero));

        // Remove from backpack: item stays alive, detached, tag cleared, and automatically unequipped.
        Assert.True(driver.RemoveBackpackItem(hero, sword));
        Assert.True(driver.IsAlive(sword));
        Assert.True(driver.IsItem(sword));
        Assert.True(driver.IsEquipment(sword));
        Assert.Null(driver.GetContainerOwner(sword));
        Assert.False(driver.IsInBackpack(sword));
        Assert.False(driver.IsInBank(sword));
        Assert.Empty(driver.GetBackpackItems(hero));
        Assert.Equal(0, driver.GetContainedItemCount(hero));
        Assert.Equal(0, driver.CalculateCarriedWeight(hero));
        Assert.Empty(driver.GetEquippedItems(hero));
        Assert.Empty(driver.GetEquipmentHolders(sword));
        Assert.Equal(0, driver.CalculateTotalAttack(hero));

        // Removing again is a safe no-op returning false.
        Assert.False(driver.RemoveBackpackItem(hero, sword));

        // Detached item is still alive and can later be picked up by another character.
        driver.AddBackpackItem(ally, sword);
        Assert.Equal(ally, driver.GetContainerOwner(sword));
        Assert.True(driver.IsInBackpack(sword));
        Assert.True(driver.TryEquipItem(ally, sword));
    }

    [Fact]
    public void RemoveBankItem_DetachesWithoutDeleting_AndRejectsWrongContainerOwnerOrType()
    {
        var driver = CreateDriver();
        var hero = driver.CreateCharacter("hero", "Ariadna", 10, 100, 100);
        var ally = driver.CreateCharacter("ally", "Borin", 8, 100, 50);
        var guild = driver.CreateGuild("g1", "Guardia", 10);
        var ingot = driver.CreateItem("ingot", "Lingote", DriverItemRarity.Uncommon, 25, 40);

        driver.AddBankItem(hero, ingot);
        Assert.Equal(25, driver.CalculateBankWeight(hero));

        // Wrong container (backpack vs bank) and wrong owner return false without detaching.
        Assert.False(driver.RemoveBackpackItem(hero, ingot));
        Assert.False(driver.RemoveBankItem(ally, ingot));
        Assert.True(driver.IsInBank(ingot));
        Assert.Equal(hero, driver.GetContainerOwner(ingot));

        // Wrong domain types throw ArgumentException.
        Assert.Throws<ArgumentException>(() => driver.RemoveBankItem(guild, ingot));
        Assert.Throws<ArgumentException>(() => driver.RemoveBankItem(hero, guild));

        // Correct removal detaches cleanly without deleting.
        Assert.True(driver.RemoveBankItem(hero, ingot));
        Assert.True(driver.IsAlive(ingot));
        Assert.Null(driver.GetContainerOwner(ingot));
        Assert.False(driver.IsInBank(ingot));
        Assert.Empty(driver.GetBankItems(hero));
        Assert.Equal(0, driver.CalculateBankWeight(hero));
    }
}
