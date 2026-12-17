using Pilot.Inventory.Generated;
using Runtime.Friflo.Serialization;

namespace Runtime.Friflo.Tests;

internal static class PilotInventorySerialization
{
    public static FrifloSerializationRegistry CreateRegistry()
    {
        var registry = new FrifloSerializationRegistry();

        registry.RegisterEnum(
            new EnumKeyMap<ItemRarity>("inv.enum.item_rarity")
                .Add(ItemRarity.Common, "common", "Common")
                .Add(ItemRarity.Uncommon, "uncommon", "Uncommon")
                .Add(ItemRarity.Rare, "rare", "Rare")
                .Add(ItemRarity.Epic, "epic", "Epic")
                .Add(ItemRarity.Legendary, "legendary", "Legendary"));

        registry.RegisterEnum(
            new EnumKeyMap<EquipmentSlot>("inv.enum.equipment_slot")
                .Add(EquipmentSlot.Head, "head", "Head")
                .Add(EquipmentSlot.Chest, "chest", "Chest")
                .Add(EquipmentSlot.MainHand, "main_hand", "MainHand")
                .Add(EquipmentSlot.OffHand, "off_hand", "OffHand")
                .Add(EquipmentSlot.Ring, "ring", "Ring"));

        registry
            .RegisterTag<CharacterTag>("inv.tag.character")
            .RegisterTag<ItemTag>("inv.tag.item")
            .RegisterTag<EquipmentTag>("inv.tag.equipment")
            .RegisterTag<GuildTag>("inv.tag.guild")
            .RegisterTag<QuestBoundTag>("inv.tag.quest_bound")
            .RegisterTag<BackpackItemTag>("inv.tag.backpack_item")
            .RegisterTag<BankItemTag>("inv.tag.bank_item");

        registry.RegisterComponent<IdentityData>(
            "inv.identity",
            write: (w, c) =>
            {
                w.WriteString("code", c.Code);
                w.WriteString("display_name", c.DisplayName);
            },
            read: r => new IdentityData
            {
                Code = r.ReadString("code"),
                DisplayName = r.ReadString("display_name")
            });

        registry.RegisterComponent<GuildInfo>(
            "inv.guild_info",
            write: (w, c) => w.WriteInt32("max_members", c.MaxMembers),
            read: r => new GuildInfo
            {
                MaxMembers = r.ReadInt32("max_members")
            });

        registry.RegisterComponent<CharacterStats>(
            "inv.character_stats",
            write: (w, c) =>
            {
                w.WriteInt32("level", c.Level);
                w.WriteInt32("max_weight", c.MaxWeight);
                w.WriteInt32("gold", c.Gold);
            },
            read: r => new CharacterStats
            {
                Level = r.ReadInt32("level"),
                MaxWeight = r.ReadInt32("max_weight"),
                Gold = r.ReadInt32("gold")
            });

        registry.RegisterComponent<ItemData>(
            "inv.item_data",
            write: (w, c) =>
            {
                w.WriteEnum("rarity", c.Rarity);
                w.WriteInt32("weight", c.Weight);
                w.WriteInt32("value", c.Value);
            },
            read: r => new ItemData
            {
                Rarity = r.ReadEnum<ItemRarity>("rarity"),
                Weight = r.ReadInt32("weight"),
                Value = r.ReadInt32("value")
            });

        registry.RegisterComponent<EquipmentStats>(
            "inv.equipment_stats",
            write: (w, c) =>
            {
                w.WriteEnum("slot", c.Slot);
                w.WriteInt32("attack_bonus", c.AttackBonus);
                w.WriteInt32("defense_bonus", c.DefenseBonus);
            },
            read: r => new EquipmentStats
            {
                Slot = r.ReadEnum<EquipmentSlot>("slot"),
                AttackBonus = r.ReadInt32("attack_bonus"),
                DefenseBonus = r.ReadInt32("defense_bonus")
            });

        registry.RegisterLinkComponent<GuildMemberLink>(
            "inv.guild_member_link",
            write: (w, c) => w.WriteEntityId("guild", c.Guild),
            read: r =>
            {
                int guildId = r.ReadEntityId("guild");
                return store => new GuildMemberLink { Guild = store.GetEntityById(guildId) };
            });

        registry.RegisterLinkRelation<EquippedItemLink>(
            "inv.equipped_item_link",
            write: (w, rel) =>
            {
                w.WriteEntityId("item", rel.Item);
                w.WriteEnum("slot", rel.Slot);
            },
            read: r =>
            {
                int itemId = r.ReadEntityId("item");
                var slot = r.ReadEnum<EquipmentSlot>("slot");
                return store => new EquippedItemLink { Item = store.GetEntityById(itemId), Slot = slot };
            });

        registry.RegisterValueRelation<InventoryStackRelation>(
            "inv.inventory_stack",
            write: (w, rel) =>
            {
                w.WriteString("item_code", rel.ItemCode);
                w.WriteInt32("quantity", rel.Quantity);
            },
            read: r => new InventoryStackRelation
            {
                ItemCode = r.ReadString("item_code"),
                Quantity = r.ReadInt32("quantity")
            });

        return registry;
    }

    public static FrifloStoreSerializer CreateSerializer() => new(CreateRegistry());
}
