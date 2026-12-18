using Friflo.Engine.ECS;
using Pilot.Inventory.EcsGenerated.Generated;

namespace Pilot.Inventory.EcsGenerated.Manual;

public static class InventoryLogic
{
    public static void AddStack(Entity character, string itemCode, int deltaQuantity)
    {
        if (character.IsNull || !character.Tags.Has<CharacterTag>())
        {
            throw new ArgumentException("Se esperaba una entidad válida de tipo Character.", nameof(character));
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

    public static int CalculateTotalAttack(Entity character)
    {
        int total = 0;
        foreach (var link in InventoryFactory.GetCharacterEquippedItems(character))
        {
            if (!link.Target.IsNull && link.Target.TryGetComponent(out EquipmentStats eq))
            {
                total += eq.AttackBonus;
            }
        }
        return total;
    }

    public static int CalculateCarriedWeight(Entity character) => SumContainedWeight(InventoryFactory.GetCharacterBackpackItems(character));

    public static int CalculateBankWeight(Entity character) => SumContainedWeight(InventoryFactory.GetCharacterBankItems(character));

    private static int SumContainedWeight(List<Entity> items)
    {
        int weight = 0;
        foreach (var item in items)
        {
            if (item.TryGetComponent(out ItemData data))
            {
                weight += data.Weight;
            }
        }
        return weight;
    }

    public static bool TryTransferGold(Entity from, Entity to, int amount)
    {
        if (amount <= 0)
        {
            return false;
        }

        var fromStats = from.GetComponent<CharacterStats>();
        if (fromStats.Coins < amount)
        {
            return false;
        }

        var toStats = to.GetComponent<CharacterStats>();
        fromStats.Coins -= amount;
        toStats.Coins += amount;

        InventoryFactory.SetCharacterStats(from, in fromStats);
        InventoryFactory.SetCharacterStats(to, in toStats);
        return true;
    }
}
