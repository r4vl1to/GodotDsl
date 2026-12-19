using Friflo.Engine.ECS;
using Pilot.Inventory.Generated;

namespace Pilot.Inventory.Generated
{
    public static partial class InventoryFactory
    {
        static partial void OnCharacterCreated(Entity entity)
        {
            // Lógica manual extensible: todo personaje comienza con 2 pociones pequeñas.
            AddStack(entity, "potion_small", 2);
        }

        static partial void OnBeforeEquip(Entity character, Entity equipment, ref bool allow)
        {
            // Regla de dominio manual: solo se puede equipar un objeto que esté en la mochila del propio personaje.
            if (equipment.Parent != character || !equipment.Tags.Has<BackpackItemTag>())
            {
                allow = false;
            }
        }

        static partial void OnAfterAddBackpackItem(Entity previousOwner, Entity newOwner, Entity item)
        {
            // Repetir AddBackpackItem sobre el mismo personaje conserva su equipamiento;
            // cambiar de portador desequipa del portador anterior.
            UnequipFromHolders(item, keepOwner: newOwner);
        }

        static partial void OnAfterAddBankItem(Entity previousOwner, Entity newOwner, Entity item)
        {
            // Guardar un equipo en el banco siempre lo desequipa.
            UnequipFromHolders(item, keepOwner: null);
        }

        static partial void OnAfterRemoveBackpackItem(Entity character, Entity item)
        {
            // Sacar un equipo de la mochila lo desequipa: solo puede estar equipado si permanece en la mochila del portador.
            UnequipFromHolders(item, keepOwner: null);
        }

        static partial void OnAfterRemoveBankItem(Entity character, Entity item)
        {
            // Coherente con la regla del banco: sacar del contenedor garantiza que no quede equipado por nadie.
            UnequipFromHolders(item, keepOwner: null);
        }

        private static void UnequipFromHolders(Entity item, Entity? keepOwner)
        {
            if (!item.Tags.Has<EquipmentTag>()) return;

            var holdersToUnequip = new List<Entity>();
            foreach (var link in RelationExtensions.GetIncomingLinks<EquippedItemLink>(item))
            {
                if (keepOwner is null || link.Entity != keepOwner.Value)
                {
                    holdersToUnequip.Add(link.Entity);
                }
            }

            foreach (var holder in holdersToUnequip)
            {
                UnequipItem(holder, item);
            }
        }
    }
}

namespace Pilot.Inventory.Manual
{
    public static class InventoryLogic
    {
        public static int CalculateTotalAttack(Entity character)
        {
            int total = 0;
            foreach (var link in character.GetRelations<EquippedItemLink>())
            {
                if (!link.Item.IsNull && link.Item.TryGetComponent(out EquipmentStats eq))
                {
                    total += eq.AttackBonus;
                }
            }
            return total;
        }

        public static int CalculateCarriedWeight(Entity character) => SumContainedWeight<BackpackItemTag>(character);

        public static int CalculateBankWeight(Entity character) => SumContainedWeight<BankItemTag>(character);

        private static int SumContainedWeight<TContainerTag>(Entity character) where TContainerTag : struct, ITag
        {
            int weight = 0;
            foreach (var child in character.ChildEntities)
            {
                if (child.Tags.Has<TContainerTag>() && child.TryGetComponent(out ItemData item))
                {
                    weight += item.Weight;
                }
            }
            return weight;
        }

        public static bool TryTransferGold(Entity from, Entity to, int amount)
        {
            if (amount <= 0) return false;
            var fromStats = from.GetComponent<CharacterStats>();
            if (fromStats.Gold < amount) return false;

            var toStats = to.GetComponent<CharacterStats>();
            fromStats.Gold -= amount;
            toStats.Gold += amount;

            InventoryFactory.SetCharacterStats(from, in fromStats);
            InventoryFactory.SetCharacterStats(to, in toStats);
            return true;
        }
    }
}
