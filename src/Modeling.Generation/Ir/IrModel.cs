using Modeling.Core.Model;

namespace Modeling.Generation.Ir;

public sealed record IrModel(
    string RootNamespace,
    string FactoryName,
    IrPackage Package);

public sealed record IrPackage(
    string Id,
    string Name,
    IReadOnlyList<IrEnum> Enums,
    IReadOnlyList<IrClass> Classes);

public sealed record IrEnum(
    string Id,
    string Name,
    string SerializationKey,
    string QualifiedCSharpName,
    IReadOnlyList<IrEnumMember> Members);

public sealed record IrEnumMember(
    string Id,
    string Name,
    int Value,
    string SerializationKey,
    IReadOnlyList<string> Aliases);

public sealed record IrTypeRef(
    PrimitiveKind? PrimitiveKind,
    string? EnumId,
    string? EnumName,
    bool IsNullable,
    string NonNullableCSharpTypeName,
    string CSharpTypeName)
{
    public bool IsEnum => EnumId is not null;
}

public sealed record IrComponentGroup(
    string Id,
    string Name,
    string SerializationKey,
    string QualifiedCSharpName,
    string OwnerClassId,
    string OwnerClassName,
    IReadOnlyList<IrAttribute> Attributes);

public sealed record IrAttribute(
    string Id,
    string Name,
    string ParameterName,
    string SerializationKey,
    IrTypeRef Type,
    string? DefaultValueCSharpExpression,
    string? ComponentGroupId);

public sealed record IrLinkAttribute(
    string Id,
    string Name,
    string ParameterName,
    string SerializationKey,
    IrTypeRef Type,
    string? SourceTargetAttributeId,
    string? SourceTargetAttributeName,
    string? SourceTargetComponentGroupName);

public sealed record IrReference(
    string Id,
    string Name,
    string OwnerClassId,
    string OwnerClassName,
    string TargetClassId,
    string TargetClassName,
    ReferenceCardinality Cardinality,
    bool IsContainment,
    string? ContainmentTagName,
    string? ContainmentTagSerializationKey,
    IReadOnlyList<string> CompetingContainmentTagNames,
    DeletePolicy DeletePolicy,
    string? OppositeReferenceId,
    string? OppositeOwnerClassName,
    string? OppositeReferenceName,
    ReferenceCardinality? OppositeCardinality,
    bool IsDerivedOpposite,
    ReassignPolicy? ReassignPolicy,
    OppositeConflictPolicy? OppositeConflictPolicy,
    bool IsUnique,
    bool IsOrdered,
    string? SerializationKey,
    string? TargetFieldSerializationKey,
    IReadOnlyList<IrLinkAttribute> LinkAttributes,
    IReadOnlyList<IrLinkAttribute> UniqueByAttributes,
    DuplicateTargetPolicy? DuplicateTargetPolicy);

public sealed record IrValueRelation(
    string Id,
    string Name,
    string OwnerClassId,
    string OwnerClassName,
    string SerializationKey,
    IrAttribute KeyAttribute,
    IReadOnlyList<IrAttribute> Attributes);

public sealed record IrClass(
    string Id,
    string Name,
    string? BaseClassId,
    string? BaseClassName,
    bool IsAbstract,
    bool IsMarker,
    string? TagSerializationKey,
    IReadOnlyList<string> AncestorClassNames,
    IReadOnlyList<string> ConcreteChainClassNames,
    IReadOnlyList<string> MinimalConcreteMatchClassNames,
    IReadOnlyList<string> ApplicableConcreteClassNames,
    IReadOnlyList<IrComponentGroup> OwnComponentGroups,
    IReadOnlyList<IrComponentGroup> EffectiveComponentGroups,
    IReadOnlyList<IrAttribute> OwnAttributes,
    IReadOnlyList<IrAttribute> EffectiveAttributes,
    IReadOnlyList<IrReference> References,
    IReadOnlyList<IrValueRelation> ValueRelations,
    bool HasCascadeContainment);
