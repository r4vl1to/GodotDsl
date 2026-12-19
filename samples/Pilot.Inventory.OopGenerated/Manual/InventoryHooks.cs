using Pilot.Inventory.OopGenerated.Manual;

namespace Pilot.Inventory.OopGenerated.Generated;

public static partial class InventoryFactory
{
    static partial void OnCharacterCreated(Character instance)
    {
        // Lógica manual extensible: todo personaje comienza con 2 pociones pequeñas.
        InventoryLogic.AddStack(instance, "potion_small", 2);
    }

    static partial void OnBeforeAddCharacterEquippedItems(Character owner, Equipment target, ref bool allow)
    {
        // Regla de dominio manual: solo se puede equipar un objeto que esté en la mochila del propio personaje.
        if (!ReferenceEquals(target.ContainerOwner, owner) || target.ContainmentTag != "BackpackItemTag")
        {
            allow = false;
        }
    }

    static partial void OnAfterAddCharacterBackpackItems(InventoryObject? previousOwner, Character newOwner, Item target)
    {
        // Repetir Add sobre el mismo personaje conserva su equipamiento;
        // cambiar de portador desequipa del portador anterior.
        UnequipFromHolders(target, keepOwner: newOwner);
    }

    static partial void OnAfterAddCharacterBankItems(InventoryObject? previousOwner, Character newOwner, Item target)
    {
        // Guardar un equipo en el banco siempre lo desequipa.
        UnequipFromHolders(target, keepOwner: null);
    }

    static partial void OnAfterRemoveCharacterBackpackItems(Character owner, Item target)
    {
        // Sacar un equipo de la mochila lo desequipa: solo puede estar equipado si permanece en la mochila del portador.
        UnequipFromHolders(target, keepOwner: null);
    }

    static partial void OnAfterRemoveCharacterBankItems(Character owner, Item target)
    {
        // Coherente con la regla del banco: sacar del contenedor garantiza que no quede equipado por nadie.
        UnequipFromHolders(target, keepOwner: null);
    }

    private static void UnequipFromHolders(Item item, Character? keepOwner)
    {
        if (item is not Equipment equipment)
        {
            return;
        }

        var holders = GetCharacterEquippedItemsHolders(equipment);
        foreach (var holder in holders)
        {
            if (keepOwner is null || !ReferenceEquals(holder, keepOwner))
            {
                RemoveCharacterEquippedItems(holder, equipment);
            }
        }
    }
}
