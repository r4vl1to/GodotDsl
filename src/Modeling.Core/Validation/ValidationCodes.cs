namespace Modeling.Core.Validation;

public static class ValidationCodes
{
    public const string SchemaVersionUnsupported = "MODEL_SCHEMA_VERSION_UNSUPPORTED";
    public const string PackageRequired = "MODEL_PACKAGE_REQUIRED";

    public const string ElementIdMissing = "ELEMENT_ID_MISSING";
    public const string ElementIdDuplicate = "ELEMENT_ID_DUPLICATE";
    public const string ElementNameMissing = "ELEMENT_NAME_MISSING";
    public const string MemberNameDuplicate = "MEMBER_NAME_DUPLICATE";

    public const string ClassBaseNotFound = "CLASS_BASE_NOT_FOUND";
    public const string ClassInheritanceCycle = "CLASS_INHERITANCE_CYCLE";
    public const string ClassBaseIsMarker = "CLASS_BASE_IS_MARKER";

    public const string MarkerApplicableClassNotFound = "MARKER_APPLICABLE_CLASS_NOT_FOUND";
    public const string MarkerApplicableClassesInvalid = "MARKER_APPLICABLE_CLASSES_INVALID";
    public const string MarkerHasDataMembers = "MARKER_HAS_DATA_MEMBERS";

    public const string AttributeTypeNotFound = "ATTRIBUTE_TYPE_NOT_FOUND";
    public const string AttributeComponentGroupNotFound = "ATTRIBUTE_COMPONENT_GROUP_NOT_FOUND";
    public const string AttributeCollectionUnsupported = "ATTRIBUTE_COLLECTION_UNSUPPORTED";
    public const string AttributeDefaultValueInvalid = "ATTRIBUTE_DEFAULT_VALUE_INVALID";

    public const string ReferenceTargetNotFound = "REFERENCE_TARGET_NOT_FOUND";
    public const string ReferenceOppositeNotFound = "REFERENCE_OPPOSITE_NOT_FOUND";
    public const string ReferenceOppositeAsymmetric = "REFERENCE_OPPOSITE_ASYMMETRIC";
    public const string ReferenceDerivedWithoutOpposite = "REFERENCE_DERIVED_WITHOUT_OPPOSITE";
    public const string ReferenceContainmentTagMissing = "REFERENCE_CONTAINMENT_TAG_MISSING";
    public const string ReferenceUnexpectedSerializationKey = "REFERENCE_UNEXPECTED_SERIALIZATION_KEY";

    public const string LinkAttributeTypeNotFound = "LINK_ATTRIBUTE_TYPE_NOT_FOUND";
    public const string LinkAttributeSourceNotFound = "LINK_ATTRIBUTE_SOURCE_NOT_FOUND";
    public const string ReferenceUniqueByNotFound = "REFERENCE_UNIQUE_BY_NOT_FOUND";
    public const string ReferencePolicyRequiresLinkAttributes = "REFERENCE_POLICY_REQUIRES_LINK_ATTRIBUTES";
    public const string ReferenceOppositeConflictPolicyInvalid = "REFERENCE_OPPOSITE_CONFLICT_POLICY_INVALID";
    public const string ReferenceReassignPolicyInvalid = "REFERENCE_REASSIGN_POLICY_INVALID";
    public const string ReferenceLinkFeaturesNotAllowed = "REFERENCE_LINK_FEATURES_NOT_ALLOWED";

    public const string ValueRelationKeyAttributeNotFound = "VALUE_RELATION_KEY_ATTRIBUTE_NOT_FOUND";
    public const string ValueRelationAttributeHasComponentGroup = "VALUE_RELATION_ATTRIBUTE_HAS_COMPONENT_GROUP";

    public const string SerializationKeyMissing = "SERIALIZATION_KEY_MISSING";
    public const string ComponentSerializationKeyDuplicate = "COMPONENT_SERIALIZATION_KEY_DUPLICATE";
    public const string TagSerializationKeyDuplicate = "TAG_SERIALIZATION_KEY_DUPLICATE";
    public const string FieldSerializationKeyDuplicate = "FIELD_SERIALIZATION_KEY_DUPLICATE";

    public const string EnumSerializationKeyDuplicate = "ENUM_SERIALIZATION_KEY_DUPLICATE";
    public const string EnumMemberValueDuplicate = "ENUM_MEMBER_VALUE_DUPLICATE";
    public const string EnumAliasCollision = "ENUM_ALIAS_COLLISION";

    public const string FrifloReservedName = "FRIFLO_RESERVED_NAME";
}
