using Friflo.Engine.ECS;
using Pilot.Inventory.EcsGenerated.Manual;

namespace Pilot.Inventory.EcsGenerated.Generated;

public static partial class InventoryFactory
{
    static partial void OnCharacterCreated(Entity entity)
    {
        // Lógica manual extensible: todo personaje comienza con 2 pociones pequeñas.
        InventoryLogic.AddStack(entity, "potion_small", 2);
    }

    static partial void OnBeforeAddCharacterEquippedItems(Entity owner, Entity target, ref bool allow)
    {
        // Regla de dominio manual: solo se puede equipar un objeto que esté en la mochila del propio personaje.
        if (target.Parent != owner || !target.Tags.Has<BackpackItemTag>())
        {
            allow = false;
        }
    }

    static partial void OnAfterAddCharacterBackpackItems(Entity previousOwner, Entity newOwner, Entity target)
    {
        // Repetir Add sobre el mismo personaje conserva su equipamiento;
        // cambiar de portador desequipa del portador anterior.
        UnequipFromHolders(target, keepOwner: newOwner);
    }

    static partial void OnAfterAddCharacterBankItems(Entity previousOwner, Entity newOwner, Entity target)
    {
        // Guardar un equipo en el banco siempre lo desequipa.
        UnequipFromHolders(target, keepOwner: null);
    }

    static partial void OnAfterRemoveCharacterBackpackItems(Entity owner, Entity target)
    {
        // Sacar un equipo de la mochila lo desequipa: solo puede estar equipado si permanece en la mochila del portador.
        UnequipFromHolders(target, keepOwner: null);
    }

    static partial void OnAfterRemoveCharacterBankItems(Entity owner, Entity target)
    {
        // Coherente con la regla del banco: sacar del contenedor garantiza que no quede equipado por nadie.
        UnequipFromHolders(target, keepOwner: null);
    }

    private static void UnequipFromHolders(Entity item, Entity? keepOwner)
    {
        if (!item.Tags.Has<EquipmentTag>())
        {
            return;
        }

        var holders = GetCharacterEquippedItemsHolders(item);
        foreach (var holder in holders)
        {
            if (keepOwner is null || holder != keepOwner.Value)
            {
                RemoveCharacterEquippedItems(holder, item);
            }
        }
    }
}
