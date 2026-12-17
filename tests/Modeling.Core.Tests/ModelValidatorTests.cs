using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Core.Validation;
using Xunit;

namespace Modeling.Core.Tests;

public class ModelValidatorTests
{
    private readonly ModelValidator _validator = new();

    private static ModelDocument LoadValidInventoryModel() =>
        ModelSerializer.LoadFromFile(ModelSerializationTests.GetInventoryModelPath());

    private static ValidationDiagnostic AssertSingleError(ValidationResult result, string expectedCode, string expectedElementId)
    {
        Assert.False(result.IsValid);
        var match = Assert.Single(result.Errors, e => e.Code == expectedCode && e.ElementId == expectedElementId);
        Assert.False(string.IsNullOrWhiteSpace(match.Message));
        Assert.False(string.IsNullOrWhiteSpace(match.ElementKind));
        return match;
    }

    [Fact]
    public void InventoryModel_IsValid_WithNoErrorsOrWarnings()
    {
        var doc = LoadValidInventoryModel();
        var result = _validator.Validate(doc);

        Assert.True(result.IsValid, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void SchemaVersionUnsupported_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        doc.SchemaVersion = 99;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.SchemaVersionUnsupported, "<document>");
    }

    [Fact]
    public void PackageRequired_ReportsError()
    {
        var doc = new ModelDocument { SchemaVersion = 1, Package = null! };

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.PackageRequired, "<document>");
    }

    [Fact]
    public void ElementIdMissing_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.DataTypes.Add(new DataTypeDefinition
        {
            Id = "",
            Name = "MissingIdType",
            PrimitiveKind = PrimitiveKind.Boolean
        });

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ElementIdMissing, "<missing-id>");
    }

    [Fact]
    public void ElementIdDuplicate_ReportsErrorIdentifyingDuplicateElement()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.Classes.Add(new ClassDefinition
        {
            Id = "cls_item",
            Name = "DuplicateIdClass",
            IsAbstract = false,
            IsMarker = false,
            TagSerializationKey = "inv.tag.dup_id_class"
        });

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ElementIdDuplicate, "cls_item");
    }

    [Fact]
    public void ElementNameMissing_ReportsErrorIdentifyingElement()
    {
        var doc = LoadValidInventoryModel();
        var guild = doc.Package.FindClass("cls_guild")!;
        guild.Attributes[0].Name = "   ";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ElementNameMissing, "attr_guild_max_members");
    }

    [Fact]
    public void MemberNameDuplicate_InPackageAndClassAndContainmentTag_ReportsErrors()
    {
        var doc = LoadValidInventoryModel();
        // Duplicate type name in package
        doc.Package.Classes.Add(new ClassDefinition
        {
            Id = "cls_dup_name",
            Name = "Item",
            IsAbstract = false,
            IsMarker = false,
            TagSerializationKey = "inv.tag.dup_name"
        });

        // Duplicate member name inside a class
        var guild = doc.Package.FindClass("cls_guild")!;
        guild.Attributes.Add(new AttributeDefinition
        {
            Id = "attr_guild_dup_name",
            Name = "MaxMembers",
            TypeId = "dt_int32",
            IsNullable = false,
            DefaultValue = ModelValue.FromInteger(1),
            ComponentGroupId = "grp_guild_info",
            SerializationKey = "max_members_alt"
        });

        // Duplicate containmentTagName across references
        var character = doc.Package.FindClass("cls_character")!;
        character.References.Single(r => r.Id == "ref_character_bank_items").ContainmentTagName = "BackpackItemTag";

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.MemberNameDuplicate && e.ElementId == "cls_dup_name");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.MemberNameDuplicate && e.ElementId == "attr_guild_dup_name");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.MemberNameDuplicate && e.ElementId == "ref_character_bank_items");
    }

    [Fact]
    public void ClassBaseNotFound_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.FindClass("cls_guild")!.BaseClassId = "cls_does_not_exist";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ClassBaseNotFound, "cls_guild");
    }

    [Fact]
    public void ClassInheritanceCycle_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.FindClass("cls_named_entity")!.BaseClassId = "cls_equipment";

        var result = _validator.Validate(doc);

        Assert.False(result.IsValid);
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ClassInheritanceCycle && e.ElementId == "cls_named_entity");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ClassInheritanceCycle && e.ElementId == "cls_equipment");
    }

    [Fact]
    public void ClassBaseIsMarker_ReportsErrorForInheritingMarkerOrMarkerWithBase()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.FindClass("cls_guild")!.BaseClassId = "cls_quest_bound";
        doc.Package.FindClass("cls_quest_bound")!.BaseClassId = "cls_named_entity";

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ClassBaseIsMarker && e.ElementId == "cls_guild");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ClassBaseIsMarker && e.ElementId == "cls_quest_bound");
    }

    [Fact]
    public void MarkerApplicableClassNotFound_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.FindClass("cls_quest_bound")!.ApplicableToClassIds = ["cls_missing_target"];

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.MarkerApplicableClassNotFound, "cls_quest_bound");
    }

    [Fact]
    public void MarkerApplicableClassesInvalid_OnNonMarkerAndDuplicateEntry_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.FindClass("cls_guild")!.ApplicableToClassIds = ["cls_character"];
        doc.Package.FindClass("cls_quest_bound")!.ApplicableToClassIds = ["cls_character", "cls_character"];

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.MarkerApplicableClassesInvalid && e.ElementId == "cls_guild");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.MarkerApplicableClassesInvalid && e.ElementId == "cls_quest_bound");
    }

    [Fact]
    public void MarkerHasDataMembers_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var marker = doc.Package.FindClass("cls_quest_bound")!;
        marker.ComponentGroups.Add(new ComponentGroupDefinition
        {
            Id = "grp_marker_bad",
            Name = "MarkerBadData",
            SerializationKey = "inv.marker_bad"
        });

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.MarkerHasDataMembers, "cls_quest_bound");
    }

    [Fact]
    public void AttributeTypeNotFound_ReportsErrorWhenMissingOrPointingToClass()
    {
        var doc = LoadValidInventoryModel();
        var guild = doc.Package.FindClass("cls_guild")!;
        guild.Attributes[0].TypeId = "cls_item"; // Classes are not valid Attribute types

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.AttributeTypeNotFound, "attr_guild_max_members");
    }

    [Fact]
    public void AttributeComponentGroupNotFound_ReportsErrorWhenGroupBelongsToAnotherClass()
    {
        var doc = LoadValidInventoryModel();
        var guild = doc.Package.FindClass("cls_guild")!;
        // grp_identity_data belongs to NamedEntity, not Guild
        guild.Attributes[0].ComponentGroupId = "grp_identity_data";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.AttributeComponentGroupNotFound, "attr_guild_max_members");
    }

    [Fact]
    public void AttributeCollectionUnsupported_RejectsSimpleListOnClassAndValueRelationAttributes()
    {
        var doc = LoadValidInventoryModel();
        var guild = doc.Package.FindClass("cls_guild")!;
        guild.Attributes[0].IsCollection = true;

        var character = doc.Package.FindClass("cls_character")!;
        character.ValueRelations[0].Attributes[1].IsCollection = true;

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.AttributeCollectionUnsupported && e.ElementId == "attr_guild_max_members");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.AttributeCollectionUnsupported && e.ElementId == "attr_stack_quantity");
    }

    [Fact]
    public void AttributeDefaultValueInvalid_RejectsEnumNameInsteadOfMemberId_AndWrongPrimitiveType()
    {
        var doc = LoadValidInventoryModel();
        // Enum defaultValue must be member ID ("en_slot_main_hand"), not member Name ("MainHand")
        var equip = doc.Package.FindClass("cls_equipment")!;
        equip.Attributes.Single(a => a.Id == "attr_equip_slot").DefaultValue = ModelValue.FromString("MainHand");

        // Int32 attribute cannot have string defaultValue
        var guild = doc.Package.FindClass("cls_guild")!;
        guild.Attributes[0].DefaultValue = ModelValue.FromString("fifty");

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.AttributeDefaultValueInvalid && e.ElementId == "attr_equip_slot");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.AttributeDefaultValueInvalid && e.ElementId == "attr_guild_max_members");
    }

    [Fact]
    public void ReferenceTargetNotFound_ReportsErrorForMissingOrMarkerTarget()
    {
        var doc = LoadValidInventoryModel();
        var character = doc.Package.FindClass("cls_character")!;
        character.References.Single(r => r.Id == "ref_character_bank_items").TargetClassId = "cls_quest_bound";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceTargetNotFound, "ref_character_bank_items");
    }

    [Fact]
    public void ReferenceOppositeNotFound_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var character = doc.Package.FindClass("cls_character")!;
        character.References.Single(r => r.Id == "ref_character_guild").OppositeReferenceId = "ref_missing_opp";

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ReferenceOppositeNotFound && e.ElementId == "ref_character_guild");
    }

    [Fact]
    public void ReferenceOppositeAsymmetric_ReportsErrorWhenNotMutualOrBothDerived()
    {
        var doc = LoadValidInventoryModel();
        var guildMembers = doc.Package.FindClass("cls_guild")!.References.Single(r => r.Id == "ref_guild_members");
        guildMembers.OppositeReferenceId = null;
        guildMembers.IsDerivedOpposite = false;
        guildMembers.SerializationKey = "inv.guild_members_temp";
        guildMembers.TargetFieldSerializationKey = "member";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceOppositeAsymmetric, "ref_character_guild");

        // Also test both marked as derived opposite
        var doc2 = LoadValidInventoryModel();
        var charGuild = doc2.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        charGuild.IsDerivedOpposite = true;
        charGuild.SerializationKey = null;
        charGuild.TargetFieldSerializationKey = null;

        var result2 = _validator.Validate(doc2);

        Assert.Contains(result2.Errors, e => e.Code == ValidationCodes.ReferenceOppositeAsymmetric && e.ElementId == "ref_character_guild");
        Assert.Contains(result2.Errors, e => e.Code == ValidationCodes.ReferenceOppositeAsymmetric && e.ElementId == "ref_guild_members");
    }

    [Fact]
    public void ReferenceDerivedWithoutOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var guildMembers = doc.Package.FindClass("cls_guild")!.References.Single(r => r.Id == "ref_guild_members");
        var charGuild = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        guildMembers.OppositeReferenceId = null;
        charGuild.OppositeReferenceId = null;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceDerivedWithoutOpposite, "ref_guild_members");
    }

    [Fact]
    public void ReferenceContainmentTagMissing_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var backpack = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_backpack_items");
        backpack.ContainmentTagSerializationKey = null;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceContainmentTagMissing, "ref_character_backpack_items");
    }

    [Fact]
    public void ReferenceUnexpectedSerializationKey_ReportsErrorOnContainmentAndDerivedOpposite()
    {
        var doc = LoadValidInventoryModel();
        var backpack = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_backpack_items");
        backpack.SerializationKey = "inv.should_not_exist";

        var guildMembers = doc.Package.FindClass("cls_guild")!.References.Single(r => r.Id == "ref_guild_members");
        guildMembers.SerializationKey = "inv.derived_should_not_exist";

        var charGuild = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        charGuild.ContainmentTagName = "UnexpectedTag";

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ReferenceUnexpectedSerializationKey && e.ElementId == "ref_character_backpack_items");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ReferenceUnexpectedSerializationKey && e.ElementId == "ref_guild_members");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.ReferenceUnexpectedSerializationKey && e.ElementId == "ref_character_guild");
    }

    [Fact]
    public void LinkAttributeTypeNotFound_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped.LinkAttributes![0].TypeId = "enum_missing";
        equipped.LinkAttributes[0].SourceTargetAttributeId = null;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.LinkAttributeTypeNotFound, "lattr_equipped_slot");
    }

    [Fact]
    public void LinkAttributeSourceNotFound_ReportsErrorForUnknownOrMismatchedType()
    {
        var doc = LoadValidInventoryModel();
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped.LinkAttributes![0].SourceTargetAttributeId = "attr_nonexistent_on_equipment";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.LinkAttributeSourceNotFound, "lattr_equipped_slot");

        // Type mismatch against an existing attribute on target class (attr_equip_attack_bonus is Int32, linkAttr is EquipmentSlot)
        var doc2 = LoadValidInventoryModel();
        var equipped2 = doc2.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped2.LinkAttributes![0].SourceTargetAttributeId = "attr_equip_attack_bonus";

        var result2 = _validator.Validate(doc2);

        AssertSingleError(result2, ValidationCodes.LinkAttributeSourceNotFound, "lattr_equipped_slot");
    }

    [Fact]
    public void ReferenceUniqueByNotFound_RejectsAttributeNameInsteadOfId_AndDuplicateId()
    {
        var doc = LoadValidInventoryModel();
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        // Passing linkAttribute Name ("Slot") instead of ID ("lattr_equipped_slot") must fail
        equipped.UniqueBy = ["Slot"];

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceUniqueByNotFound, "ref_character_equipped_items");

        var doc2 = LoadValidInventoryModel();
        var equipped2 = doc2.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped2.UniqueBy = ["lattr_equipped_slot", "lattr_equipped_slot"];

        var result2 = _validator.Validate(doc2);

        AssertSingleError(result2, ValidationCodes.ReferenceUniqueByNotFound, "ref_character_equipped_items");
    }

    [Fact]
    public void ValueRelationKeyAttributeNotFound_ReportsErrorForMissingOrNullableKey()
    {
        var doc = LoadValidInventoryModel();
        var stacks = doc.Package.FindClass("cls_character")!.ValueRelations[0];
        stacks.KeyAttributeId = "attr_missing_key";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ValueRelationKeyAttributeNotFound, "vrel_character_inventory_stacks");

        var doc2 = LoadValidInventoryModel();
        var stacks2 = doc2.Package.FindClass("cls_character")!.ValueRelations[0];
        stacks2.Attributes.Single(a => a.Id == "attr_stack_item_code").IsNullable = true;

        var result2 = _validator.Validate(doc2);

        AssertSingleError(result2, ValidationCodes.ValueRelationKeyAttributeNotFound, "attr_stack_item_code");
    }

    [Fact]
    public void ValueRelationAttributeHasComponentGroup_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var stacks = doc.Package.FindClass("cls_character")!.ValueRelations[0];
        stacks.Attributes[0].ComponentGroupId = "grp_character_stats";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ValueRelationAttributeHasComponentGroup, "attr_stack_item_code");
    }

    [Fact]
    public void SerializationKeyMissing_ReportsErrorAcrossElements()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.FindClass("cls_guild")!.TagSerializationKey = "";
        doc.Package.FindClass("cls_guild")!.ComponentGroups[0].SerializationKey = "";
        doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild").SerializationKey = "";
        doc.Package.FindClass("cls_character")!.ValueRelations[0].SerializationKey = "";

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.SerializationKeyMissing && e.ElementId == "cls_guild");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.SerializationKeyMissing && e.ElementId == "grp_guild_info");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.SerializationKeyMissing && e.ElementId == "ref_character_guild");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.SerializationKeyMissing && e.ElementId == "vrel_character_inventory_stacks");
    }

    [Fact]
    public void ComponentSerializationKeyDuplicate_DetectsCollisionsAcrossGroupsReferencesAndValueRelations()
    {
        // ComponentGroup vs Reference
        var doc1 = LoadValidInventoryModel();
        doc1.Package.FindClass("cls_character")!.References
            .Single(r => r.Id == "ref_character_guild").SerializationKey = "inv.guild_info";
        AssertSingleError(_validator.Validate(doc1), ValidationCodes.ComponentSerializationKeyDuplicate, "ref_character_guild");

        // Reference vs ValueRelation
        var doc2 = LoadValidInventoryModel();
        doc2.Package.FindClass("cls_character")!.ValueRelations[0].SerializationKey = "inv.equipped_item_link";
        AssertSingleError(_validator.Validate(doc2), ValidationCodes.ComponentSerializationKeyDuplicate, "vrel_character_inventory_stacks");

        // ComponentGroup vs ComponentGroup
        var doc3 = LoadValidInventoryModel();
        doc3.Package.FindClass("cls_equipment")!.ComponentGroups[0].SerializationKey = "inv.item_data";
        AssertSingleError(_validator.Validate(doc3), ValidationCodes.ComponentSerializationKeyDuplicate, "grp_equipment_stats");
    }

    [Fact]
    public void TagSerializationKeyDuplicate_DetectsCollisionBetweenClassTagAndContainmentTag()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.FindClass("cls_character")!.References
            .Single(r => r.Id == "ref_character_backpack_items").ContainmentTagSerializationKey = "inv.tag.item";

        var result = _validator.Validate(doc);

        // Class cls_item is processed after cls_character or vice-versa; both identify the conflicting element
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.TagSerializationKeyDuplicate);
        Assert.False(result.IsValid);
    }

    [Fact]
    public void FieldSerializationKeyDuplicate_DetectsCollisionsInComponentGroupValueRelationAndLink()
    {
        var doc = LoadValidInventoryModel();
        // Duplicate field key in ComponentGroup
        var charStatsAttrs = doc.Package.FindClass("cls_character")!.Attributes;
        charStatsAttrs.Single(a => a.Id == "attr_char_gold").SerializationKey = "level";

        // Duplicate field key in ValueRelation
        var stackAttrs = doc.Package.FindClass("cls_character")!.ValueRelations[0].Attributes;
        stackAttrs.Single(a => a.Id == "attr_stack_quantity").SerializationKey = "item_code";

        // LinkAttribute key colliding with TargetFieldSerializationKey
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped.LinkAttributes![0].SerializationKey = "item";

        var result = _validator.Validate(doc);

        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.FieldSerializationKeyDuplicate && e.ElementId == "attr_char_gold");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.FieldSerializationKeyDuplicate && e.ElementId == "attr_stack_quantity");
        Assert.Contains(result.Errors, e => e.Code == ValidationCodes.FieldSerializationKeyDuplicate && e.ElementId == "lattr_equipped_slot");
    }

    [Fact]
    public void EnumSerializationKeyDuplicate_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.Enums.Single(e => e.Id == "enum_equipment_slot").SerializationKey = "inv.enum.item_rarity";

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.EnumSerializationKeyDuplicate, "enum_equipment_slot");
    }

    [Fact]
    public void EnumMemberValueDuplicate_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var rarity = doc.Package.Enums.Single(e => e.Id == "enum_item_rarity");
        rarity.Members.Single(m => m.Id == "en_rarity_rare").Value = 0;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.EnumMemberValueDuplicate, "en_rarity_rare");
    }

    [Fact]
    public void EnumAliasCollision_DetectsAliasVsKeyAndAliasVsAliasCollisions()
    {
        // Alias colliding with another member's serializationKey
        var doc1 = LoadValidInventoryModel();
        var slotEnum1 = doc1.Package.Enums.Single(e => e.Id == "enum_equipment_slot");
        slotEnum1.Members.Single(m => m.Id == "en_slot_off_hand").Aliases.Add("main_hand");
        AssertSingleError(_validator.Validate(doc1), ValidationCodes.EnumAliasCollision, "en_slot_off_hand");

        // Alias colliding with another member's alias
        var doc2 = LoadValidInventoryModel();
        var slotEnum2 = doc2.Package.Enums.Single(e => e.Id == "enum_equipment_slot");
        slotEnum2.Members.Single(m => m.Id == "en_slot_ring").Aliases.Add("MainHand");
        AssertSingleError(_validator.Validate(doc2), ValidationCodes.EnumAliasCollision, "en_slot_ring");
    }

    [Fact]
    public void FrifloReservedName_EmitsNonBlockingWarning()
    {
        var doc = LoadValidInventoryModel();
        doc.Package.Classes.Add(new ClassDefinition
        {
            Id = "cls_position",
            Name = "Position",
            IsAbstract = false,
            IsMarker = false,
            TagSerializationKey = "inv.tag.position",
            ComponentGroups =
            [
                new ComponentGroupDefinition
                {
                    Id = "grp_transform",
                    Name = "Transform",
                    SerializationKey = "inv.transform"
                }
            ]
        });

        var result = _validator.Validate(doc);

        // Reserved names are warnings (non-blocking), per PLAN.md
        Assert.True(result.IsValid);
        Assert.Empty(result.Errors);
        Assert.Contains(result.Warnings, w => w.Code == ValidationCodes.FrifloReservedName && w.ElementId == "cls_position");
        Assert.Contains(result.Warnings, w => w.Code == ValidationCodes.FrifloReservedName && w.ElementId == "grp_transform");
    }

    [Fact]
    public void ReferenceDuplicateTargetPolicy_WithoutLinkAttributes_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped.LinkAttributes = null;
        equipped.UniqueBy = null;
        equipped.DuplicateTargetPolicy = DuplicateTargetPolicy.RejectIfLinkAttributesDiffer;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferencePolicyRequiresLinkAttributes, "ref_character_equipped_items");
    }

    [Fact]
    public void ReferenceUniqueBy_WithoutLinkAttributes_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped.LinkAttributes = null;
        equipped.DuplicateTargetPolicy = null;
        equipped.UniqueBy = ["lattr_anything"];

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferencePolicyRequiresLinkAttributes, "ref_character_equipped_items");
    }

    [Fact]
    public void ReferenceReassignPolicy_OnMultiValuedReference_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped.ReassignPolicy = ReassignPolicy.Replace;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceReassignPolicyInvalid, "ref_character_equipped_items");
    }

    [Fact]
    public void ReferenceReassignPolicy_OnDerivedOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var guildMembers = doc.Package.FindClass("cls_guild")!.References.Single(r => r.Id == "ref_guild_members");
        guildMembers.Cardinality = ReferenceCardinality.ZeroOrOne;
        guildMembers.ReassignPolicy = ReassignPolicy.Replace;

        var charGuild = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        charGuild.OppositeConflictPolicy = OppositeConflictPolicy.Reject;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceReassignPolicyInvalid, "ref_guild_members");
    }

    [Fact]
    public void ReferenceLinkFeatures_OnSingleValuedReference_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var charGuild = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        charGuild.LinkAttributes =
        [
            new LinkAttributeDefinition
            {
                Id = "lattr_guild_rank",
                Name = "Rank",
                TypeId = "dt_int32",
                SerializationKey = "rank"
            }
        ];

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceLinkFeaturesNotAllowed, "ref_character_guild");
    }

    [Fact]
    public void ReferenceLinkFeatures_OnContainmentReference_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var backpack = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_backpack_items");
        backpack.DuplicateTargetPolicy = DuplicateTargetPolicy.RejectIfLinkAttributesDiffer;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceLinkFeaturesNotAllowed, "ref_character_backpack_items");
    }

    [Fact]
    public void ReferenceLinkFeatures_OnDerivedOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var guildMembers = doc.Package.FindClass("cls_guild")!.References.Single(r => r.Id == "ref_guild_members");
        guildMembers.UniqueBy = ["lattr_anything"];

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceLinkFeaturesNotAllowed, "ref_guild_members");
    }

    [Fact]
    public void ReferenceOppositeConflictPolicy_WhenNoOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var equipped = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_equipped_items");
        equipped.OppositeConflictPolicy = OppositeConflictPolicy.Reject;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceOppositeConflictPolicyInvalid, "ref_character_equipped_items");
    }

    [Fact]
    public void ReferenceOppositeConflictPolicy_OnDerivedOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        var guildMembers = doc.Package.FindClass("cls_guild")!.References.Single(r => r.Id == "ref_guild_members");
        guildMembers.OppositeConflictPolicy = OppositeConflictPolicy.Reject;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceOppositeConflictPolicyInvalid, "ref_guild_members");
    }

    [Fact]
    public void ReferenceOppositeConflictPolicy_IncoherentWithMultiValuedOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        // ref_character_guild's opposite (ref_guild_members) is ZeroOrMany, so Reject is incoherent
        var charGuild = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        charGuild.OppositeConflictPolicy = OppositeConflictPolicy.Reject;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceOppositeConflictPolicyInvalid, "ref_character_guild");
    }

    [Fact]
    public void ReferenceOppositeConflictPolicy_NullWithMultiValuedOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        // Non-derived reference with multi-valued opposite must explicitly specify NotApplicable
        var charGuild = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        charGuild.OppositeConflictPolicy = null;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceOppositeConflictPolicyInvalid, "ref_character_guild");
    }

    [Fact]
    public void ReferenceOppositeConflictPolicy_IncoherentWithSingleValuedOpposite_ReportsError()
    {
        var doc = LoadValidInventoryModel();
        // Make ref_guild_members single-valued (ZeroOrOne); then ref_character_guild cannot use NotApplicable
        var guildMembers = doc.Package.FindClass("cls_guild")!.References.Single(r => r.Id == "ref_guild_members");
        guildMembers.Cardinality = ReferenceCardinality.ZeroOrOne;

        var result = _validator.Validate(doc);

        AssertSingleError(result, ValidationCodes.ReferenceOppositeConflictPolicyInvalid, "ref_character_guild");

        // Null OppositeConflictPolicy on a single-valued opposite is also rejected
        var charGuild = doc.Package.FindClass("cls_character")!.References.Single(r => r.Id == "ref_character_guild");
        charGuild.OppositeConflictPolicy = null;

        var result2 = _validator.Validate(doc);

        AssertSingleError(result2, ValidationCodes.ReferenceOppositeConflictPolicyInvalid, "ref_character_guild");
    }

    [Fact]
    public void ModelValidator_DoesNotEnforceFriflo256TypeLimit()
    {
        var doc = new ModelDocument
        {
            SchemaVersion = 1,
            Package = new ModelPackage
            {
                Id = "pkg_large",
                Name = "Large"
            }
        };

        for (int i = 0; i < 257; i++)
        {
            doc.Package.Classes.Add(new ClassDefinition
            {
                Id = $"cls_{i}",
                Name = $"Class{i}",
                IsAbstract = false,
                IsMarker = false,
                TagSerializationKey = $"large.tag.{i}",
                ComponentGroups =
                [
                    new ComponentGroupDefinition
                    {
                        Id = $"grp_{i}",
                        Name = $"Group{i}",
                        SerializationKey = $"large.comp.{i}"
                    }
                ]
            });
        }

        var result = _validator.Validate(doc);

        Assert.True(result.IsValid, string.Join("\n", result.Diagnostics));
        Assert.Empty(result.Errors);
        Assert.Empty(result.Warnings);
    }
}
