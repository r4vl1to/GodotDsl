using Pilot.Inventory.OopGenerated.Generated;

namespace Pilot.Inventory.OopGenerated.Manual;

public static class InventoryLogic
{
    public static void AddStack(Character character, string itemCode, int deltaQuantity)
    {
        if (character is null || character.IsDeleted)
        {
            throw new ArgumentException("Se esperaba un objeto válido y vivo de tipo Character.", nameof(character));
        }

        if (deltaQuantity == 0)
        {
            return;
        }

        if (InventoryFactory.TryGetCharacterInventoryStacks(character, itemCode, out var existing))
        {
            int nextQty = existing.Quantity + deltaQuantity;
            if (nextQty <= 0)
            {
                InventoryFactory.RemoveCharacterInventoryStacks(character, itemCode);
            }
            else
            {
                InventoryFactory.SetCharacterInventoryStacks(character, itemCode, nextQty);
            }
        }
        else if (deltaQuantity > 0)
        {
            InventoryFactory.SetCharacterInventoryStacks(character, itemCode, deltaQuantity);
        }
    }

    public static int CalculateTotalAttack(Character character)
    {
        int total = 0;
        foreach (var link in InventoryFactory.GetCharacterEquippedItems(character))
        {
            if (!link.Target.IsDeleted)
            {
                total += link.Target.AttackBonus;
            }
        }
        return total;
    }

    public static int CalculateCarriedWeight(Character character) => SumWeight(InventoryFactory.GetCharacterBackpackItems(character));

    public static int CalculateBankWeight(Character character) => SumWeight(InventoryFactory.GetCharacterBankItems(character));

    private static int SumWeight(List<Item> items)
    {
        int total = 0;
        foreach (var item in items)
        {
            total += item.Weight;
        }
        return total;
    }

    public static bool TryTransferGold(Character from, Character to, int amount)
    {
        if (amount <= 0 || from.Coins < amount)
        {
            return false;
        }

        from.Coins -= amount;
        to.Coins += amount;
        return true;
    }
}
