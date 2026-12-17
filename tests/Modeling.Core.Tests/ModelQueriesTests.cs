using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Xunit;

namespace Modeling.Core.Tests;

public class ModelQueriesTests
{
    [Fact]
    public void ApplicableToClassIds_IncludesDirectAndTransitiveSubclasses()
    {
        var doc = ModelSerializer.LoadFromFile(ModelSerializationTests.GetInventoryModelPath());
        var package = doc.Package;

        // Add a second-level subclass: Weapon -> Equipment -> Item -> NamedEntity
        package.Classes.Add(new ClassDefinition
        {
            Id = "cls_weapon",
            Name = "Weapon",
            BaseClassId = "cls_equipment",
            IsAbstract = false,
            IsMarker = false,
            TagSerializationKey = "inv.tag.weapon"
        });

        // Add a marker targeting Item (should apply to Item, Equipment, and Weapon)
        package.Classes.Add(new ClassDefinition
        {
            Id = "cls_soulbound",
            Name = "Soulbound",
            IsAbstract = false,
            IsMarker = true,
            ApplicableToClassIds = ["cls_item"],
            TagSerializationKey = "inv.tag.soulbound"
        });

        Assert.True(package.IsMarkerApplicableTo("cls_quest_bound", "cls_character"));
        Assert.False(package.IsMarkerApplicableTo("cls_quest_bound", "cls_item"));
        Assert.False(package.IsMarkerApplicableTo("cls_quest_bound", "cls_quest_bound"));

        Assert.True(package.IsMarkerApplicableTo("cls_soulbound", "cls_item"));
        Assert.True(package.IsMarkerApplicableTo("cls_soulbound", "cls_equipment"));
        Assert.True(package.IsMarkerApplicableTo("cls_soulbound", "cls_weapon"));
        Assert.False(package.IsMarkerApplicableTo("cls_soulbound", "cls_named_entity"));
        Assert.False(package.IsMarkerApplicableTo("cls_soulbound", "cls_character"));
        Assert.False(package.IsMarkerApplicableTo("cls_soulbound", "cls_guild"));

        var applicableIds = package.GetApplicableClasses("cls_soulbound").Select(c => c.Id).ToList();
        Assert.Equal(["cls_item", "cls_equipment", "cls_weapon"], applicableIds);
    }

    [Fact]
    public void EffectiveAttributesAndComponentGroups_IncludeInheritedBaseChainInOrder()
    {
        var doc = ModelSerializer.LoadFromFile(ModelSerializationTests.GetInventoryModelPath());
        var package = doc.Package;

        var groupIds = package.GetEffectiveComponentGroups("cls_equipment").Select(g => g.Id).ToList();
        Assert.Equal(["grp_identity_data", "grp_item_data", "grp_equipment_stats"], groupIds);

        var attrIds = package.GetEffectiveAttributes("cls_equipment").Select(a => a.Id).ToList();
        Assert.Equal(
            [
                "attr_named_code",
                "attr_named_display_name",
                "attr_item_rarity",
                "attr_item_weight",
                "attr_item_value",
                "attr_equip_slot",
                "attr_equip_attack_bonus",
                "attr_equip_defense_bonus"
            ],
            attrIds);
    }
}
