using Modeling.Core.Model;

namespace Modeling.Core.Validation;

public sealed class ModelValidator
{
    private static readonly HashSet<string> FrifloReservedNames = new(StringComparer.Ordinal)
    {
        "Position",
        "Rotation",
        "Scale3",
        "Transform",
        "EntityName",
        "Disabled",
        "TreeNode",
        "UniqueEntity"
    };

    public ValidationResult Validate(ModelDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var diagnostics = new List<ValidationDiagnostic>();

        if (document.SchemaVersion != ModelDocument.CurrentSchemaVersion)
        {
            AddError(
                diagnostics,
                ValidationCodes.SchemaVersionUnsupported,
                $"Unsupported schemaVersion '{document.SchemaVersion}'. Expected {ModelDocument.CurrentSchemaVersion}.",
                "<document>",
                "ModelDocument");
        }

        if (document.Package is null)
        {
            AddError(
                diagnostics,
                ValidationCodes.PackageRequired,
                "Model document must define a non-null package.",
                "<document>",
                "ModelDocument");
            return new ValidationResult(diagnostics);
        }

        var package = document.Package;
        ValidatePackage(package, diagnostics);

        return new ValidationResult(diagnostics);
    }

    private static void ValidatePackage(ModelPackage package, List<ValidationDiagnostic> diagnostics)
    {
        var seenIds = new Dictionary<string, (string Kind, string? Name)>(StringComparer.Ordinal);
        var dataTypesById = new Dictionary<string, DataTypeDefinition>(StringComparer.Ordinal);
        var enumsById = new Dictionary<string, EnumDefinition>(StringComparer.Ordinal);
        var classesById = new Dictionary<string, ClassDefinition>(StringComparer.Ordinal);
        var referencesById = new Dictionary<string, (ClassDefinition Owner, ReferenceDefinition Reference)>(StringComparer.Ordinal);

        RegisterIdAndName(package.Id, package.Name, "Package", seenIds, diagnostics);

        var packageTypeNames = new HashSet<string>(StringComparer.Ordinal);
        var enumSerializationKeys = new Dictionary<string, string>(StringComparer.Ordinal);
        var componentGroupNames = new Dictionary<string, string>(StringComparer.Ordinal);
        var containmentTagNames = new Dictionary<string, string>(StringComparer.Ordinal);

        // Pass 1: register IDs, names, and lookup indexes.
        foreach (var dt in package.DataTypes)
        {
            RegisterIdAndName(dt.Id, dt.Name, "DataType", seenIds, diagnostics);
            if (!string.IsNullOrWhiteSpace(dt.Id))
            {
                dataTypesById.TryAdd(dt.Id, dt);
            }

            if (!string.IsNullOrWhiteSpace(dt.Name) && !packageTypeNames.Add(dt.Name))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.MemberNameDuplicate,
                    $"Duplicate type name '{dt.Name}' in package '{package.Name}'.",
                    dt.Id,
                    "DataType",
                    dt.Name);
            }
        }

        foreach (var en in package.Enums)
        {
            RegisterIdAndName(en.Id, en.Name, "Enum", seenIds, diagnostics);
            if (!string.IsNullOrWhiteSpace(en.Id))
            {
                enumsById.TryAdd(en.Id, en);
            }

            if (!string.IsNullOrWhiteSpace(en.Name) && !packageTypeNames.Add(en.Name))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.MemberNameDuplicate,
                    $"Duplicate type name '{en.Name}' in package '{package.Name}'.",
                    en.Id,
                    "Enum",
                    en.Name);
            }

            CheckFrifloReservedName(en.Name, en.Id, "Enum", diagnostics);

            if (string.IsNullOrWhiteSpace(en.SerializationKey))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.SerializationKeyMissing,
                    $"Enum '{en.Name}' must define a non-empty serializationKey.",
                    en.Id,
                    "Enum",
                    en.Name);
            }
            else if (!enumSerializationKeys.TryAdd(en.SerializationKey, en.Id))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.EnumSerializationKeyDuplicate,
                    $"Duplicate enum serializationKey '{en.SerializationKey}' on enum '{en.Name}' (already used by '{enumSerializationKeys[en.SerializationKey]}').",
                    en.Id,
                    "Enum",
                    en.Name);
            }

            ValidateEnumMembers(en, seenIds, diagnostics);
        }

        foreach (var cls in package.Classes)
        {
            RegisterIdAndName(cls.Id, cls.Name, "Class", seenIds, diagnostics);
            if (!string.IsNullOrWhiteSpace(cls.Id))
            {
                classesById.TryAdd(cls.Id, cls);
            }

            if (!string.IsNullOrWhiteSpace(cls.Name) && !packageTypeNames.Add(cls.Name))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.MemberNameDuplicate,
                    $"Duplicate type name '{cls.Name}' in package '{package.Name}'.",
                    cls.Id,
                    "Class",
                    cls.Name);
            }

            CheckFrifloReservedName(cls.Name, cls.Id, "Class", diagnostics);

            foreach (var group in cls.ComponentGroups)
            {
                RegisterIdAndName(group.Id, group.Name, "ComponentGroup", seenIds, diagnostics);
                CheckFrifloReservedName(group.Name, group.Id, "ComponentGroup", diagnostics);
                if (!string.IsNullOrWhiteSpace(group.Name) && !componentGroupNames.TryAdd(group.Name, group.Id))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.MemberNameDuplicate,
                        $"Duplicate componentGroup name '{group.Name}' (already used by '{componentGroupNames[group.Name]}').",
                        group.Id,
                        "ComponentGroup",
                        group.Name);
                }
            }

            foreach (var attr in cls.Attributes)
            {
                RegisterIdAndName(attr.Id, attr.Name, "Attribute", seenIds, diagnostics);
            }

            foreach (var reference in cls.References)
            {
                RegisterIdAndName(reference.Id, reference.Name, "Reference", seenIds, diagnostics);
                CheckFrifloReservedName(reference.Name, reference.Id, "Reference", diagnostics);
                if (!string.IsNullOrWhiteSpace(reference.Id))
                {
                    referencesById.TryAdd(reference.Id, (cls, reference));
                }

                if (reference.LinkAttributes is not null)
                {
                    foreach (var linkAttr in reference.LinkAttributes)
                    {
                        RegisterIdAndName(linkAttr.Id, linkAttr.Name, "LinkAttribute", seenIds, diagnostics);
                    }
                }
            }

            foreach (var vrel in cls.ValueRelations)
            {
                RegisterIdAndName(vrel.Id, vrel.Name, "ValueRelation", seenIds, diagnostics);
                CheckFrifloReservedName(vrel.Name, vrel.Id, "ValueRelation", diagnostics);
                foreach (var attr in vrel.Attributes)
                {
                    RegisterIdAndName(attr.Id, attr.Name, "ValueRelationAttribute", seenIds, diagnostics);
                }
            }
        }

        // Pass 2: cross-reference, hierarchy, serialization key spaces, and semantic rules.
        var componentSerializationKeys = new Dictionary<string, (string ElementId, string Kind)>(StringComparer.Ordinal);
        var tagSerializationKeys = new Dictionary<string, (string ElementId, string Kind)>(StringComparer.Ordinal);

        foreach (var cls in package.Classes)
        {
            ValidateClassHierarchyAndMarkers(cls, classesById, diagnostics);

            // Tag key on non-abstract classes (and markers).
            if (!cls.IsAbstract)
            {
                if (string.IsNullOrWhiteSpace(cls.TagSerializationKey))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.SerializationKeyMissing,
                        $"Concrete or marker class '{cls.Name}' must define a non-empty tagSerializationKey.",
                        cls.Id,
                        "Class",
                        cls.Name);
                }
                else
                {
                    RegisterTagKey(cls.TagSerializationKey, cls.Id, "Class", cls.Name, tagSerializationKeys, diagnostics);
                }
            }
            else if (!string.IsNullOrWhiteSpace(cls.TagSerializationKey))
            {
                RegisterTagKey(cls.TagSerializationKey, cls.Id, "Class", cls.Name, tagSerializationKeys, diagnostics);
            }

            // Component groups on this class.
            var classGroupsById = new Dictionary<string, ComponentGroupDefinition>(StringComparer.Ordinal);
            foreach (var group in cls.ComponentGroups)
            {
                if (!string.IsNullOrWhiteSpace(group.Id))
                {
                    classGroupsById.TryAdd(group.Id, group);
                }

                if (string.IsNullOrWhiteSpace(group.SerializationKey))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.SerializationKeyMissing,
                        $"ComponentGroup '{group.Name}' must define a non-empty serializationKey.",
                        group.Id,
                        "ComponentGroup",
                        group.Name);
                }
                else
                {
                    RegisterComponentKey(group.SerializationKey, group.Id, "ComponentGroup", group.Name, componentSerializationKeys, diagnostics);
                }
            }

            // Member name uniqueness within the class (attributes, references, valueRelations).
            var classMemberNames = new HashSet<string>(StringComparer.Ordinal);
            var groupFieldKeys = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

            foreach (var attr in cls.Attributes)
            {
                if (!string.IsNullOrWhiteSpace(attr.Name) && !classMemberNames.Add(attr.Name))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.MemberNameDuplicate,
                        $"Duplicate member name '{attr.Name}' on class '{cls.Name}'.",
                        attr.Id,
                        "Attribute",
                        attr.Name);
                }

                if (string.IsNullOrWhiteSpace(attr.ComponentGroupId) || !classGroupsById.ContainsKey(attr.ComponentGroupId))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.AttributeComponentGroupNotFound,
                        $"Attribute '{attr.Name}' on class '{cls.Name}' references unknown componentGroupId '{attr.ComponentGroupId}'.",
                        attr.Id,
                        "Attribute",
                        attr.Name);
                }
                else if (!string.IsNullOrWhiteSpace(attr.SerializationKey))
                {
                    if (!groupFieldKeys.TryGetValue(attr.ComponentGroupId, out var keysInGroup))
                    {
                        keysInGroup = new Dictionary<string, string>(StringComparer.Ordinal);
                        groupFieldKeys[attr.ComponentGroupId] = keysInGroup;
                    }

                    if (!keysInGroup.TryAdd(attr.SerializationKey, attr.Id))
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.FieldSerializationKeyDuplicate,
                            $"Duplicate field serializationKey '{attr.SerializationKey}' in componentGroup '{attr.ComponentGroupId}' (already used by '{keysInGroup[attr.SerializationKey]}').",
                            attr.Id,
                            "Attribute",
                            attr.Name);
                    }
                }

                ValidateAttributeCommon(attr, "Attribute", dataTypesById, enumsById, diagnostics);
            }

            foreach (var reference in cls.References)
            {
                if (!string.IsNullOrWhiteSpace(reference.Name) && !classMemberNames.Add(reference.Name))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.MemberNameDuplicate,
                        $"Duplicate member name '{reference.Name}' on class '{cls.Name}'.",
                        reference.Id,
                        "Reference",
                        reference.Name);
                }

                ValidateReference(
                    package,
                    cls,
                    reference,
                    classesById,
                    dataTypesById,
                    enumsById,
                    referencesById,
                    containmentTagNames,
                    componentSerializationKeys,
                    tagSerializationKeys,
                    diagnostics);
            }

            foreach (var vrel in cls.ValueRelations)
            {
                if (!string.IsNullOrWhiteSpace(vrel.Name) && !classMemberNames.Add(vrel.Name))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.MemberNameDuplicate,
                        $"Duplicate member name '{vrel.Name}' on class '{cls.Name}'.",
                        vrel.Id,
                        "ValueRelation",
                        vrel.Name);
                }

                ValidateValueRelation(
                    vrel,
                    dataTypesById,
                    enumsById,
                    componentSerializationKeys,
                    diagnostics);
            }
        }
    }

    private static void ValidateEnumMembers(
        EnumDefinition en,
        Dictionary<string, (string Kind, string? Name)> seenIds,
        List<ValidationDiagnostic> diagnostics)
    {
        var memberNames = new HashSet<string>(StringComparer.Ordinal);
        var memberValues = new Dictionary<int, string>();
        var usedKeysAndAliases = new Dictionary<string, (string MemberId, string Source)>(StringComparer.Ordinal);

        foreach (var member in en.Members)
        {
            RegisterIdAndName(member.Id, member.Name, "EnumMember", seenIds, diagnostics);

            if (!string.IsNullOrWhiteSpace(member.Name) && !memberNames.Add(member.Name))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.MemberNameDuplicate,
                    $"Duplicate enum member name '{member.Name}' in enum '{en.Name}'.",
                    member.Id,
                    "EnumMember",
                    member.Name);
            }

            if (!memberValues.TryAdd(member.Value, member.Id))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.EnumMemberValueDuplicate,
                    $"Duplicate enum numeric value '{member.Value}' on member '{member.Name}' in enum '{en.Name}' (already used by '{memberValues[member.Value]}').",
                    member.Id,
                    "EnumMember",
                    member.Name);
            }

            if (string.IsNullOrWhiteSpace(member.SerializationKey))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.SerializationKeyMissing,
                    $"Enum member '{member.Name}' in enum '{en.Name}' must define a non-empty serializationKey.",
                    member.Id,
                    "EnumMember",
                    member.Name);
            }
            else if (!usedKeysAndAliases.TryAdd(member.SerializationKey, (member.Id, "serializationKey")))
            {
                var existing = usedKeysAndAliases[member.SerializationKey];
                AddError(
                    diagnostics,
                    ValidationCodes.EnumAliasCollision,
                    $"Enum serializationKey '{member.SerializationKey}' on member '{member.Name}' collides with {existing.Source} of member '{existing.MemberId}' in enum '{en.Name}'.",
                    member.Id,
                    "EnumMember",
                    member.Name);
            }

            foreach (var alias in member.Aliases)
            {
                if (string.IsNullOrWhiteSpace(alias))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.EnumAliasCollision,
                        $"Enum member '{member.Name}' in enum '{en.Name}' contains an empty or whitespace alias.",
                        member.Id,
                        "EnumMember",
                        member.Name);
                    continue;
                }

                if (!usedKeysAndAliases.TryAdd(alias, (member.Id, "alias")))
                {
                    var existing = usedKeysAndAliases[alias];
                    AddError(
                        diagnostics,
                        ValidationCodes.EnumAliasCollision,
                        $"Enum alias '{alias}' on member '{member.Name}' collides with {existing.Source} of member '{existing.MemberId}' in enum '{en.Name}'.",
                        member.Id,
                        "EnumMember",
                        member.Name);
                }
            }
        }
    }

    private static void ValidateClassHierarchyAndMarkers(
        ClassDefinition cls,
        Dictionary<string, ClassDefinition> classesById,
        List<ValidationDiagnostic> diagnostics)
    {
        if (cls.IsMarker)
        {
            if (cls.IsAbstract)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ClassBaseIsMarker,
                    $"Marker class '{cls.Name}' cannot be abstract.",
                    cls.Id,
                    "Class",
                    cls.Name);
            }

            if (!string.IsNullOrWhiteSpace(cls.BaseClassId))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ClassBaseIsMarker,
                    $"Marker class '{cls.Name}' cannot declare a baseClassId ('{cls.BaseClassId}').",
                    cls.Id,
                    "Class",
                    cls.Name);
            }

            if (cls.ComponentGroups.Count > 0 || cls.Attributes.Count > 0 || cls.References.Count > 0 || cls.ValueRelations.Count > 0)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.MarkerHasDataMembers,
                    $"Marker class '{cls.Name}' cannot define componentGroups, attributes, references, or valueRelations.",
                    cls.Id,
                    "Class",
                    cls.Name);
            }

            if (cls.ApplicableToClassIds is not null)
            {
                var seenTargets = new HashSet<string>(StringComparer.Ordinal);
                foreach (var targetId in cls.ApplicableToClassIds)
                {
                    if (!seenTargets.Add(targetId))
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.MarkerApplicableClassesInvalid,
                            $"Marker class '{cls.Name}' lists duplicate applicableToClassId '{targetId}'.",
                            cls.Id,
                            "Class",
                            cls.Name);
                    }

                    if (!classesById.TryGetValue(targetId, out var targetClass) || targetClass.IsMarker)
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.MarkerApplicableClassNotFound,
                            $"Marker class '{cls.Name}' references invalid or unknown applicableToClassId '{targetId}'.",
                            cls.Id,
                            "Class",
                            cls.Name);
                    }
                }
            }

            return;
        }

        // Non-marker class checks
        if (cls.ApplicableToClassIds is not null)
        {
            AddError(
                diagnostics,
                ValidationCodes.MarkerApplicableClassesInvalid,
                $"Non-marker class '{cls.Name}' must not define applicableToClassIds.",
                cls.Id,
                "Class",
                cls.Name);
        }

        if (!string.IsNullOrWhiteSpace(cls.BaseClassId))
        {
            if (!classesById.TryGetValue(cls.BaseClassId, out var baseClass))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ClassBaseNotFound,
                    $"Class '{cls.Name}' references unknown baseClassId '{cls.BaseClassId}'.",
                    cls.Id,
                    "Class",
                    cls.Name);
            }
            else if (baseClass.IsMarker)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ClassBaseIsMarker,
                    $"Class '{cls.Name}' cannot inherit from marker class '{baseClass.Name}' ('{baseClass.Id}').",
                    cls.Id,
                    "Class",
                    cls.Name);
            }
            else
            {
                // Detect inheritance cycles.
                var visited = new HashSet<string>(StringComparer.Ordinal) { cls.Id };
                var current = baseClass;
                while (current is not null)
                {
                    if (!visited.Add(current.Id))
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.ClassInheritanceCycle,
                            $"Class '{cls.Name}' participates in an inheritance cycle involving '{current.Id}'.",
                            cls.Id,
                            "Class",
                            cls.Name);
                        break;
                    }

                    if (string.IsNullOrWhiteSpace(current.BaseClassId) ||
                        !classesById.TryGetValue(current.BaseClassId, out current))
                    {
                        break;
                    }
                }
            }
        }
    }

    private static void ValidateAttributeCommon(
        AttributeDefinition attr,
        string elementKind,
        Dictionary<string, DataTypeDefinition> dataTypesById,
        Dictionary<string, EnumDefinition> enumsById,
        List<ValidationDiagnostic> diagnostics)
    {
        if (attr.IsCollection)
        {
            AddError(
                diagnostics,
                ValidationCodes.AttributeCollectionUnsupported,
                $"Attribute '{attr.Name}' uses a simple collection/list (isCollection = true), which is not supported in v1. Use ValueRelation or Reference instead.",
                attr.Id,
                elementKind,
                attr.Name);
        }

        if (string.IsNullOrWhiteSpace(attr.SerializationKey))
        {
            AddError(
                diagnostics,
                ValidationCodes.SerializationKeyMissing,
                $"Attribute '{attr.Name}' must define a non-empty serializationKey.",
                attr.Id,
                elementKind,
                attr.Name);
        }

        DataTypeDefinition? dataType = null;
        EnumDefinition? enumDef = null;
        bool isDataType = !string.IsNullOrWhiteSpace(attr.TypeId) && dataTypesById.TryGetValue(attr.TypeId, out dataType);
        bool isEnum = !isDataType && !string.IsNullOrWhiteSpace(attr.TypeId) && enumsById.TryGetValue(attr.TypeId, out enumDef);

        if (!isDataType && !isEnum)
        {
            AddError(
                diagnostics,
                ValidationCodes.AttributeTypeNotFound,
                $"Attribute '{attr.Name}' references unknown typeId '{attr.TypeId}'.",
                attr.Id,
                elementKind,
                attr.Name);
            return;
        }

        if (attr.DefaultValue is not null)
        {
            if (isDataType)
            {
                if (!IsValidDataTypeDefaultValue(dataType!.PrimitiveKind, attr.DefaultValue))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.AttributeDefaultValueInvalid,
                        $"Attribute '{attr.Name}' has defaultValue {attr.DefaultValue}, which is incompatible with DataType '{dataType.Name}' ({dataType.PrimitiveKind}).",
                        attr.Id,
                        elementKind,
                        attr.Name);
                }
            }
            else if (isEnum)
            {
                bool validMemberId = attr.DefaultValue.Kind == ModelValueKind.String &&
                    enumDef!.Members.Any(m => string.Equals(m.Id, attr.DefaultValue.StringValue, StringComparison.Ordinal));
                if (!validMemberId)
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.AttributeDefaultValueInvalid,
                        $"Attribute '{attr.Name}' has enum defaultValue {attr.DefaultValue}, which must match a member ID of enum '{enumDef!.Name}'.",
                        attr.Id,
                        elementKind,
                        attr.Name);
                }
            }
        }
    }

    private static bool IsValidDataTypeDefaultValue(PrimitiveKind kind, ModelValue value) => kind switch
    {
        PrimitiveKind.String => value.Kind == ModelValueKind.String,
        PrimitiveKind.Int32 => value.Kind == ModelValueKind.Integer &&
            value.IntegerValue is >= int.MinValue and <= int.MaxValue,
        PrimitiveKind.Int64 => value.Kind == ModelValueKind.Integer,
        PrimitiveKind.Byte => value.Kind == ModelValueKind.Integer &&
            value.IntegerValue is >= byte.MinValue and <= byte.MaxValue,
        PrimitiveKind.Single or PrimitiveKind.Double or PrimitiveKind.Decimal =>
            value.Kind is ModelValueKind.Integer or ModelValueKind.Float,
        PrimitiveKind.Boolean => value.Kind == ModelValueKind.Boolean,
        PrimitiveKind.Guid => value.Kind == ModelValueKind.String && Guid.TryParse(value.StringValue, out _),
        _ => false
    };

    private static void ValidateReference(
        ModelPackage package,
        ClassDefinition owner,
        ReferenceDefinition reference,
        Dictionary<string, ClassDefinition> classesById,
        Dictionary<string, DataTypeDefinition> dataTypesById,
        Dictionary<string, EnumDefinition> enumsById,
        Dictionary<string, (ClassDefinition Owner, ReferenceDefinition Reference)> referencesById,
        Dictionary<string, string> containmentTagNames,
        Dictionary<string, (string ElementId, string Kind)> componentSerializationKeys,
        Dictionary<string, (string ElementId, string Kind)> tagSerializationKeys,
        List<ValidationDiagnostic> diagnostics)
    {
        ClassDefinition? targetClass = null;
        if (string.IsNullOrWhiteSpace(reference.TargetClassId) ||
            !classesById.TryGetValue(reference.TargetClassId, out targetClass) ||
            targetClass.IsMarker)
        {
            AddError(
                diagnostics,
                ValidationCodes.ReferenceTargetNotFound,
                $"Reference '{reference.Name}' on class '{owner.Name}' references invalid or unknown targetClassId '{reference.TargetClassId}'.",
                reference.Id,
                "Reference",
                reference.Name);
            targetClass = null;
        }

        // Opposite validation.
        if (reference.IsDerivedOpposite && string.IsNullOrWhiteSpace(reference.OppositeReferenceId))
        {
            AddError(
                diagnostics,
                ValidationCodes.ReferenceDerivedWithoutOpposite,
                $"Reference '{reference.Name}' on class '{owner.Name}' has isDerivedOpposite = true without oppositeReferenceId.",
                reference.Id,
                "Reference",
                reference.Name);
        }

        ReferenceDefinition? resolvedOpposite = null;
        if (!string.IsNullOrWhiteSpace(reference.OppositeReferenceId))
        {
            if (!referencesById.TryGetValue(reference.OppositeReferenceId, out var oppositeInfo))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceOppositeNotFound,
                    $"Reference '{reference.Name}' on class '{owner.Name}' references unknown oppositeReferenceId '{reference.OppositeReferenceId}'.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
            else
            {
                var (oppOwner, oppRef) = oppositeInfo;
                resolvedOpposite = oppRef;
                bool isSelfOpposite = string.Equals(reference.Id, oppRef.Id, StringComparison.Ordinal);
                bool pointsBack = string.Equals(oppRef.OppositeReferenceId, reference.Id, StringComparison.Ordinal);
                bool ownerMatchesTarget = string.Equals(oppOwner.Id, reference.TargetClassId, StringComparison.Ordinal);
                bool targetMatchesOwner = string.Equals(oppRef.TargetClassId, owner.Id, StringComparison.Ordinal);
                bool bothDerived = reference.IsDerivedOpposite && oppRef.IsDerivedOpposite;

                if (isSelfOpposite || !pointsBack || !ownerMatchesTarget || !targetMatchesOwner || bothDerived)
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.ReferenceOppositeAsymmetric,
                        $"Reference '{reference.Name}' ('{reference.Id}') and its opposite '{oppRef.Name}' ('{oppRef.Id}') are not symmetric or both are marked derived.",
                        reference.Id,
                        "Reference",
                        reference.Name);
                }
            }
        }

        // OppositeConflictPolicy coherence with opposite reference and its cardinality.
        if (string.IsNullOrWhiteSpace(reference.OppositeReferenceId))
        {
            if (reference.OppositeConflictPolicy is not null)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceOppositeConflictPolicyInvalid,
                    $"Reference '{reference.Name}' has no oppositeReferenceId and must not specify oppositeConflictPolicy ('{reference.OppositeConflictPolicy}').",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }
        else if (reference.IsDerivedOpposite)
        {
            if (reference.OppositeConflictPolicy is not null)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceOppositeConflictPolicyInvalid,
                    $"Derived opposite reference '{reference.Name}' must not specify oppositeConflictPolicy ('{reference.OppositeConflictPolicy}').",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }
        else if (resolvedOpposite is not null)
        {
            bool oppositeIsSingleValued = resolvedOpposite.Cardinality is ReferenceCardinality.One or ReferenceCardinality.ZeroOrOne;
            if (oppositeIsSingleValued)
            {
                if (reference.OppositeConflictPolicy is null or OppositeConflictPolicy.NotApplicable)
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.ReferenceOppositeConflictPolicyInvalid,
                        $"Reference '{reference.Name}' has single-valued opposite '{resolvedOpposite.Name}' ({resolvedOpposite.Cardinality}) and must specify oppositeConflictPolicy 'Reject' or 'Replace'.",
                        reference.Id,
                        "Reference",
                        reference.Name);
                }
            }
            else if (reference.OppositeConflictPolicy != OppositeConflictPolicy.NotApplicable)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceOppositeConflictPolicyInvalid,
                    $"Reference '{reference.Name}' has multi-valued opposite '{resolvedOpposite.Name}' ({resolvedOpposite.Cardinality}) and must explicitly specify oppositeConflictPolicy 'NotApplicable'.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }

        // ReassignPolicy is only allowed on non-derived single-valued references (One / ZeroOrOne).
        if (reference.ReassignPolicy is not null)
        {
            bool isSingleValued = reference.Cardinality is ReferenceCardinality.One or ReferenceCardinality.ZeroOrOne;
            if (reference.IsDerivedOpposite || !isSingleValued)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceReassignPolicyInvalid,
                    $"Reference '{reference.Name}' cannot declare reassignPolicy '{reference.ReassignPolicy}': reassignPolicy is only valid on non-derived references with cardinality One or ZeroOrOne.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }

        // Serialization keys vs containment vs derived opposite.
        if (reference.IsContainment)
        {
            if (string.IsNullOrWhiteSpace(reference.ContainmentTagName) ||
                string.IsNullOrWhiteSpace(reference.ContainmentTagSerializationKey))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceContainmentTagMissing,
                    $"Containment reference '{reference.Name}' on class '{owner.Name}' must define both containmentTagName and containmentTagSerializationKey.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
            else
            {
                if (!containmentTagNames.TryAdd(reference.ContainmentTagName, reference.Id))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.MemberNameDuplicate,
                        $"Duplicate containmentTagName '{reference.ContainmentTagName}' on reference '{reference.Name}' (already used by '{containmentTagNames[reference.ContainmentTagName]}').",
                        reference.Id,
                        "Reference",
                        reference.Name);
                }

                RegisterTagKey(
                    reference.ContainmentTagSerializationKey,
                    reference.Id,
                    "Reference",
                    reference.Name,
                    tagSerializationKeys,
                    diagnostics);
            }

            if (!string.IsNullOrWhiteSpace(reference.SerializationKey) ||
                !string.IsNullOrWhiteSpace(reference.TargetFieldSerializationKey))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceUnexpectedSerializationKey,
                    $"Containment reference '{reference.Name}' must not define serializationKey or targetFieldSerializationKey.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(reference.ContainmentTagName) ||
                !string.IsNullOrWhiteSpace(reference.ContainmentTagSerializationKey))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferenceUnexpectedSerializationKey,
                    $"Non-containment reference '{reference.Name}' must not define containmentTagName or containmentTagSerializationKey.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            if (reference.IsDerivedOpposite)
            {
                if (!string.IsNullOrWhiteSpace(reference.SerializationKey) ||
                    !string.IsNullOrWhiteSpace(reference.TargetFieldSerializationKey))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.ReferenceUnexpectedSerializationKey,
                        $"Derived opposite reference '{reference.Name}' must not define serializationKey or targetFieldSerializationKey.",
                        reference.Id,
                        "Reference",
                        reference.Name);
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(reference.SerializationKey))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.SerializationKeyMissing,
                        $"Non-containment reference '{reference.Name}' on class '{owner.Name}' must define a non-empty serializationKey.",
                        reference.Id,
                        "Reference",
                        reference.Name);
                }
                else
                {
                    RegisterComponentKey(
                        reference.SerializationKey,
                        reference.Id,
                        "Reference",
                        reference.Name,
                        componentSerializationKeys,
                        diagnostics);
                }

                if (string.IsNullOrWhiteSpace(reference.TargetFieldSerializationKey))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.SerializationKeyMissing,
                        $"Non-containment reference '{reference.Name}' on class '{owner.Name}' must define a non-empty targetFieldSerializationKey.",
                        reference.Id,
                        "Reference",
                        reference.Name);
                }
            }
        }

        // LinkAttributes and UniqueBy validation.
        var linkAttrIds = new HashSet<string>(StringComparer.Ordinal);
        var linkAttrNames = new HashSet<string>(StringComparer.Ordinal);
        var linkFieldKeys = new Dictionary<string, string>(StringComparer.Ordinal);

        if (!string.IsNullOrWhiteSpace(reference.TargetFieldSerializationKey))
        {
            linkFieldKeys[reference.TargetFieldSerializationKey] = reference.Id;
        }

        Dictionary<string, AttributeDefinition>? effectiveTargetAttrs = null;
        if (targetClass is not null)
        {
            effectiveTargetAttrs = new Dictionary<string, AttributeDefinition>(StringComparer.Ordinal);
            foreach (var targetAttr in package.GetEffectiveAttributes(targetClass.Id))
            {
                if (!string.IsNullOrWhiteSpace(targetAttr.Id))
                {
                    effectiveTargetAttrs.TryAdd(targetAttr.Id, targetAttr);
                }
            }
        }

        if (reference.LinkAttributes is not null)
        {
            foreach (var linkAttr in reference.LinkAttributes)
            {
                if (!string.IsNullOrWhiteSpace(linkAttr.Id))
                {
                    linkAttrIds.Add(linkAttr.Id);
                }

                if (!string.IsNullOrWhiteSpace(linkAttr.Name) && !linkAttrNames.Add(linkAttr.Name))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.MemberNameDuplicate,
                        $"Duplicate linkAttribute name '{linkAttr.Name}' on reference '{reference.Name}'.",
                        linkAttr.Id,
                        "LinkAttribute",
                        linkAttr.Name);
                }

                bool validType = !string.IsNullOrWhiteSpace(linkAttr.TypeId) &&
                    (dataTypesById.ContainsKey(linkAttr.TypeId) || enumsById.ContainsKey(linkAttr.TypeId));
                if (!validType)
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.LinkAttributeTypeNotFound,
                        $"LinkAttribute '{linkAttr.Name}' on reference '{reference.Name}' references unknown typeId '{linkAttr.TypeId}'.",
                        linkAttr.Id,
                        "LinkAttribute",
                        linkAttr.Name);
                }

                if (!string.IsNullOrWhiteSpace(linkAttr.SourceTargetAttributeId) && effectiveTargetAttrs is not null)
                {
                    if (!effectiveTargetAttrs.TryGetValue(linkAttr.SourceTargetAttributeId, out var sourceAttr))
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.LinkAttributeSourceNotFound,
                            $"LinkAttribute '{linkAttr.Name}' references unknown sourceTargetAttributeId '{linkAttr.SourceTargetAttributeId}' on target class '{targetClass!.Name}'.",
                            linkAttr.Id,
                            "LinkAttribute",
                            linkAttr.Name);
                    }
                    else if (!string.Equals(sourceAttr.TypeId, linkAttr.TypeId, StringComparison.Ordinal))
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.LinkAttributeSourceNotFound,
                            $"LinkAttribute '{linkAttr.Name}' typeId '{linkAttr.TypeId}' does not match sourceTargetAttribute '{sourceAttr.Id}' typeId '{sourceAttr.TypeId}'.",
                            linkAttr.Id,
                            "LinkAttribute",
                            linkAttr.Name);
                    }
                }

                if (string.IsNullOrWhiteSpace(linkAttr.SerializationKey))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.SerializationKeyMissing,
                        $"LinkAttribute '{linkAttr.Name}' on reference '{reference.Name}' must define a non-empty serializationKey.",
                        linkAttr.Id,
                        "LinkAttribute",
                        linkAttr.Name);
                }
                else if (!linkFieldKeys.TryAdd(linkAttr.SerializationKey, linkAttr.Id))
                {
                    AddError(
                        diagnostics,
                        ValidationCodes.FieldSerializationKeyDuplicate,
                        $"LinkAttribute '{linkAttr.Name}' serializationKey '{linkAttr.SerializationKey}' collides with '{linkFieldKeys[linkAttr.SerializationKey]}' on reference '{reference.Name}'.",
                        linkAttr.Id,
                        "LinkAttribute",
                        linkAttr.Name);
                }
            }
        }

        bool supportsLinkFeatures = !reference.IsContainment &&
            !reference.IsDerivedOpposite &&
            reference.Cardinality is ReferenceCardinality.ZeroOrMany or ReferenceCardinality.OneOrMany;

        bool declaresLinkFeatures = reference.LinkAttributes is not null ||
            reference.UniqueBy is not null ||
            reference.DuplicateTargetPolicy is not null;

        if (!supportsLinkFeatures && declaresLinkFeatures)
        {
            AddError(
                diagnostics,
                ValidationCodes.ReferenceLinkFeaturesNotAllowed,
                $"Reference '{reference.Name}' cannot declare linkAttributes, uniqueBy, or duplicateTargetPolicy: in v1 they are only allowed on non-containment, non-derived references with cardinality ZeroOrMany or OneOrMany.",
                reference.Id,
                "Reference",
                reference.Name);
        }

        bool hasLinkAttributes = reference.LinkAttributes is { Count: > 0 };
        if (supportsLinkFeatures && !hasLinkAttributes && reference.DuplicateTargetPolicy is not null)
        {
            AddError(
                diagnostics,
                ValidationCodes.ReferencePolicyRequiresLinkAttributes,
                $"Reference '{reference.Name}' declares duplicateTargetPolicy '{reference.DuplicateTargetPolicy}' without any linkAttributes.",
                reference.Id,
                "Reference",
                reference.Name);
        }

        if (reference.UniqueBy is not null)
        {
            if (supportsLinkFeatures && !hasLinkAttributes)
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ReferencePolicyRequiresLinkAttributes,
                    $"Reference '{reference.Name}' declares uniqueBy without any linkAttributes.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
            else if (hasLinkAttributes)
            {
                var seenUniqueIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var uniqueLinkAttrId in reference.UniqueBy)
                {
                    if (string.IsNullOrWhiteSpace(uniqueLinkAttrId) || !linkAttrIds.Contains(uniqueLinkAttrId))
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.ReferenceUniqueByNotFound,
                            $"Reference '{reference.Name}' uniqueBy entry '{uniqueLinkAttrId}' must reference a LinkAttribute ID declared on the same reference.",
                            reference.Id,
                            "Reference",
                            reference.Name);
                    }
                    else if (!seenUniqueIds.Add(uniqueLinkAttrId))
                    {
                        AddError(
                            diagnostics,
                            ValidationCodes.ReferenceUniqueByNotFound,
                            $"Reference '{reference.Name}' contains duplicate uniqueBy entry '{uniqueLinkAttrId}'.",
                            reference.Id,
                            "Reference",
                            reference.Name);
                    }
                }
            }
        }
    }

    private static void ValidateValueRelation(
        ValueRelationDefinition vrel,
        Dictionary<string, DataTypeDefinition> dataTypesById,
        Dictionary<string, EnumDefinition> enumsById,
        Dictionary<string, (string ElementId, string Kind)> componentSerializationKeys,
        List<ValidationDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(vrel.SerializationKey))
        {
            AddError(
                diagnostics,
                ValidationCodes.SerializationKeyMissing,
                $"ValueRelation '{vrel.Name}' must define a non-empty serializationKey.",
                vrel.Id,
                "ValueRelation",
                vrel.Name);
        }
        else
        {
            RegisterComponentKey(
                vrel.SerializationKey,
                vrel.Id,
                "ValueRelation",
                vrel.Name,
                componentSerializationKeys,
                diagnostics);
        }

        var attrsById = new Dictionary<string, AttributeDefinition>(StringComparer.Ordinal);
        var attrNames = new HashSet<string>(StringComparer.Ordinal);
        var fieldKeys = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var attr in vrel.Attributes)
        {
            if (!string.IsNullOrWhiteSpace(attr.Id))
            {
                attrsById.TryAdd(attr.Id, attr);
            }

            if (!string.IsNullOrWhiteSpace(attr.Name) && !attrNames.Add(attr.Name))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.MemberNameDuplicate,
                    $"Duplicate attribute name '{attr.Name}' in ValueRelation '{vrel.Name}'.",
                    attr.Id,
                    "ValueRelationAttribute",
                    attr.Name);
            }

            if (!string.IsNullOrWhiteSpace(attr.ComponentGroupId))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.ValueRelationAttributeHasComponentGroup,
                    $"Attribute '{attr.Name}' inside ValueRelation '{vrel.Name}' must not declare a componentGroupId.",
                    attr.Id,
                    "ValueRelationAttribute",
                    attr.Name);
            }

            if (!string.IsNullOrWhiteSpace(attr.SerializationKey) && !fieldKeys.TryAdd(attr.SerializationKey, attr.Id))
            {
                AddError(
                    diagnostics,
                    ValidationCodes.FieldSerializationKeyDuplicate,
                    $"Duplicate field serializationKey '{attr.SerializationKey}' in ValueRelation '{vrel.Name}' (already used by '{fieldKeys[attr.SerializationKey]}').",
                    attr.Id,
                    "ValueRelationAttribute",
                    attr.Name);
            }

            ValidateAttributeCommon(attr, "ValueRelationAttribute", dataTypesById, enumsById, diagnostics);
        }

        if (string.IsNullOrWhiteSpace(vrel.KeyAttributeId) || !attrsById.TryGetValue(vrel.KeyAttributeId, out var keyAttr))
        {
            AddError(
                diagnostics,
                ValidationCodes.ValueRelationKeyAttributeNotFound,
                $"ValueRelation '{vrel.Name}' references unknown keyAttributeId '{vrel.KeyAttributeId}'.",
                vrel.Id,
                "ValueRelation",
                vrel.Name);
        }
        else if (keyAttr.IsNullable)
        {
            AddError(
                diagnostics,
                ValidationCodes.ValueRelationKeyAttributeNotFound,
                $"Key attribute '{keyAttr.Name}' ('{keyAttr.Id}') of ValueRelation '{vrel.Name}' cannot be nullable.",
                keyAttr.Id,
                "ValueRelationAttribute",
                keyAttr.Name);
        }
    }

    private static void RegisterIdAndName(
        string id,
        string name,
        string kind,
        Dictionary<string, (string Kind, string? Name)> seenIds,
        List<ValidationDiagnostic> diagnostics)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            AddError(
                diagnostics,
                ValidationCodes.ElementIdMissing,
                $"{kind} '{name}' must define a non-empty id.",
                "<missing-id>",
                kind,
                name);
        }
        else if (!seenIds.TryAdd(id, (kind, name)))
        {
            var existing = seenIds[id];
            AddError(
                diagnostics,
                ValidationCodes.ElementIdDuplicate,
                $"Duplicate element id '{id}' on {kind} '{name}' (already used by {existing.Kind} '{existing.Name}').",
                id,
                kind,
                name);
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            AddError(
                diagnostics,
                ValidationCodes.ElementNameMissing,
                $"{kind} '{id}' must define a non-empty name.",
                string.IsNullOrWhiteSpace(id) ? "<missing-id>" : id,
                kind,
                name);
        }
    }

    private static void RegisterComponentKey(
        string key,
        string elementId,
        string kind,
        string? name,
        Dictionary<string, (string ElementId, string Kind)> componentKeys,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!componentKeys.TryAdd(key, (elementId, kind)))
        {
            var existing = componentKeys[key];
            AddError(
                diagnostics,
                ValidationCodes.ComponentSerializationKeyDuplicate,
                $"Duplicate component serializationKey '{key}' on {kind} '{name}' ('{elementId}'); already used by {existing.Kind} '{existing.ElementId}'.",
                elementId,
                kind,
                name);
        }
    }

    private static void RegisterTagKey(
        string key,
        string elementId,
        string kind,
        string? name,
        Dictionary<string, (string ElementId, string Kind)> tagKeys,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!tagKeys.TryAdd(key, (elementId, kind)))
        {
            var existing = tagKeys[key];
            AddError(
                diagnostics,
                ValidationCodes.TagSerializationKeyDuplicate,
                $"Duplicate tag serializationKey '{key}' on {kind} '{name}' ('{elementId}'); already used by {existing.Kind} '{existing.ElementId}'.",
                elementId,
                kind,
                name);
        }
    }

    private static void CheckFrifloReservedName(
        string name,
        string elementId,
        string kind,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!string.IsNullOrWhiteSpace(name) && FrifloReservedNames.Contains(name))
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Warning,
                ValidationCodes.FrifloReservedName,
                $"{kind} '{name}' uses a Friflo ECS reserved name; generated code will require global:: qualification.",
                elementId,
                kind,
                name));
        }
    }

    private static void AddError(
        List<ValidationDiagnostic> diagnostics,
        string code,
        string message,
        string elementId,
        string elementKind,
        string? elementName = null)
    {
        diagnostics.Add(new ValidationDiagnostic(
            ValidationSeverity.Error,
            code,
            message,
            elementId,
            elementKind,
            elementName));
    }
}
