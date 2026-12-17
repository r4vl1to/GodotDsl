using System.Globalization;
using System.Text;
using Modeling.Core.Model;
using Modeling.Generation.Config;

namespace Modeling.Generation.Ir;

public static class IrBuilder
{
    public static IrModel Build(ModelDocument document, GenModelDocument genModel)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(genModel);

        var package = document.Package;
        string rootNs = genModel.RootNamespace;
        string factoryName = string.IsNullOrWhiteSpace(genModel.FactoryName)
            ? $"{package.Name}Factory"
            : genModel.FactoryName;

        var dataTypesById = package.DataTypes.ToDictionary(d => d.Id, StringComparer.Ordinal);
        var enumsById = package.Enums.ToDictionary(e => e.Id, StringComparer.Ordinal);
        var classesById = package.Classes.ToDictionary(c => c.Id, StringComparer.Ordinal);

        var refsById = new Dictionary<string, (ClassDefinition Owner, ReferenceDefinition Reference)>(StringComparer.Ordinal);
        var allContainmentRefs = new List<(ClassDefinition Owner, ReferenceDefinition Reference)>();
        var groupsById = new Dictionary<string, ComponentGroupDefinition>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            foreach (var group in cls.ComponentGroups)
            {
                groupsById[group.Id] = group;
            }

            foreach (var reference in cls.References)
            {
                refsById[reference.Id] = (cls, reference);
                if (reference.IsContainment)
                {
                    allContainmentRefs.Add((cls, reference));
                }
            }
        }

        // Build Enums
        var irEnums = new List<IrEnum>(package.Enums.Count);
        foreach (var en in package.Enums)
        {
            var members = en.Members
                .Select(m => new IrEnumMember(
                    m.Id,
                    m.Name,
                    m.Value,
                    m.SerializationKey,
                    m.Aliases.ToList()))
                .ToList();

            irEnums.Add(new IrEnum(
                en.Id,
                en.Name,
                en.SerializationKey,
                $"global::{rootNs}.{en.Name}",
                members));
        }

        // Build ComponentGroups per class first
        var irGroupsById = new Dictionary<string, IrComponentGroup>(StringComparer.Ordinal);
        var irOwnAttrsByClassId = new Dictionary<string, List<IrAttribute>>(StringComparer.Ordinal);
        var irOwnGroupsByClassId = new Dictionary<string, List<IrComponentGroup>>(StringComparer.Ordinal);

        foreach (var cls in package.Classes)
        {
            var ownAttrs = new List<IrAttribute>(cls.Attributes.Count);
            var attrsByGroupId = new Dictionary<string, List<IrAttribute>>(StringComparer.Ordinal);

            foreach (var attr in cls.Attributes)
            {
                var irAttr = BuildAttribute(attr, rootNs, dataTypesById, enumsById);
                ownAttrs.Add(irAttr);

                if (attr.ComponentGroupId is not null)
                {
                    if (!attrsByGroupId.TryGetValue(attr.ComponentGroupId, out var list))
                    {
                        list = [];
                        attrsByGroupId[attr.ComponentGroupId] = list;
                    }
                    list.Add(irAttr);
                }
            }

            irOwnAttrsByClassId[cls.Id] = ownAttrs;

            var ownGroups = new List<IrComponentGroup>(cls.ComponentGroups.Count);
            foreach (var group in cls.ComponentGroups)
            {
                var groupAttrs = attrsByGroupId.TryGetValue(group.Id, out var list) ? list : [];
                var irGroup = new IrComponentGroup(
                    group.Id,
                    group.Name,
                    group.SerializationKey,
                    $"global::{rootNs}.{group.Name}",
                    cls.Id,
                    cls.Name,
                    groupAttrs);
                ownGroups.Add(irGroup);
                irGroupsById[group.Id] = irGroup;
            }

            irOwnGroupsByClassId[cls.Id] = ownGroups;
        }

        // Build Classes
        var irClasses = new List<IrClass>(package.Classes.Count);
        foreach (var cls in package.Classes)
        {
            string? baseClassName = cls.BaseClassId is not null && classesById.TryGetValue(cls.BaseClassId, out var baseCls)
                ? baseCls.Name
                : null;

            var ancestors = package.GetAncestors(cls.Id);
            var ancestorChain = new List<ClassDefinition>(ancestors.Count + 1);
            for (int i = ancestors.Count - 1; i >= 0; i--)
            {
                ancestorChain.Add(ancestors[i]);
            }
            ancestorChain.Add(cls);

            var ancestorNames = ancestorChain.Take(ancestors.Count).Select(c => c.Name).ToList();
            var concreteChainNames = cls.IsMarker
                ? []
                : ancestorChain.Where(c => !c.IsAbstract).Select(c => c.Name).ToList();

            var minimalConcreteMatch = ResolveMinimalConcreteMatches(package, cls);
            var applicableConcrete = cls.IsMarker
                ? ResolveMinimalConcreteMatchesForMarker(package, cls)
                : [];

            var effectiveGroups = package.GetEffectiveComponentGroups(cls.Id)
                .Select(g => irGroupsById[g.Id])
                .ToList();

            var effectiveAttrs = new List<IrAttribute>();
            foreach (var chainCls in ancestorChain)
            {
                effectiveAttrs.AddRange(irOwnAttrsByClassId[chainCls.Id]);
            }

            var irRefs = new List<IrReference>(cls.References.Count);
            foreach (var reference in cls.References)
            {
                irRefs.Add(BuildReference(
                    package,
                    cls,
                    reference,
                    rootNs,
                    classesById,
                    dataTypesById,
                    enumsById,
                    groupsById,
                    refsById,
                    allContainmentRefs));
            }

            var irVrels = new List<IrValueRelation>(cls.ValueRelations.Count);
            foreach (var vrel in cls.ValueRelations)
            {
                var vrelAttrs = vrel.Attributes
                    .Select(a => BuildAttribute(a, rootNs, dataTypesById, enumsById))
                    .ToList();
                var keyAttr = vrelAttrs.First(a => string.Equals(a.Id, vrel.KeyAttributeId, StringComparison.Ordinal));
                irVrels.Add(new IrValueRelation(
                    vrel.Id,
                    vrel.Name,
                    cls.Id,
                    cls.Name,
                    vrel.SerializationKey,
                    keyAttr,
                    vrelAttrs));
            }

            bool hasCascadeContainment = ancestorChain.Any(c =>
                c.References.Any(r => r.IsContainment && r.DeletePolicy == DeletePolicy.Cascade));

            irClasses.Add(new IrClass(
                cls.Id,
                cls.Name,
                cls.BaseClassId,
                baseClassName,
                cls.IsAbstract,
                cls.IsMarker,
                cls.TagSerializationKey,
                ancestorNames,
                concreteChainNames,
                minimalConcreteMatch,
                applicableConcrete,
                irOwnGroupsByClassId[cls.Id],
                effectiveGroups,
                irOwnAttrsByClassId[cls.Id],
                effectiveAttrs,
                irRefs,
                irVrels,
                hasCascadeContainment));
        }

        var irPackage = new IrPackage(package.Id, package.Name, irEnums, irClasses);
        return new IrModel(rootNs, factoryName, irPackage);
    }

    private static IrAttribute BuildAttribute(
        AttributeDefinition attr,
        string rootNs,
        Dictionary<string, DataTypeDefinition> dataTypesById,
        Dictionary<string, EnumDefinition> enumsById)
    {
        var typeRef = ResolveTypeRef(attr.TypeId, attr.IsNullable, rootNs, dataTypesById, enumsById);
        string? defaultExpr = ResolveDefaultExpression(attr.DefaultValue, typeRef, enumsById, rootNs);
        return new IrAttribute(
            attr.Id,
            attr.Name,
            ToCamelCaseParameter(attr.Name),
            attr.SerializationKey,
            typeRef,
            defaultExpr,
            attr.ComponentGroupId);
    }

    private static IrReference BuildReference(
        ModelPackage package,
        ClassDefinition owner,
        ReferenceDefinition reference,
        string rootNs,
        Dictionary<string, ClassDefinition> classesById,
        Dictionary<string, DataTypeDefinition> dataTypesById,
        Dictionary<string, EnumDefinition> enumsById,
        Dictionary<string, ComponentGroupDefinition> groupsById,
        Dictionary<string, (ClassDefinition Owner, ReferenceDefinition Reference)> refsById,
        List<(ClassDefinition Owner, ReferenceDefinition Reference)> allContainmentRefs)
    {
        var targetClass = classesById[reference.TargetClassId];
        string? oppOwnerName = null;
        string? oppRefName = null;
        ReferenceCardinality? oppCard = null;
        if (reference.OppositeReferenceId is not null && refsById.TryGetValue(reference.OppositeReferenceId, out var oppInfo))
        {
            oppOwnerName = oppInfo.Owner.Name;
            oppRefName = oppInfo.Reference.Name;
            oppCard = oppInfo.Reference.Cardinality;
        }

        var competingTags = new List<string>();
        if (reference.IsContainment && reference.ContainmentTagName is not null)
        {
            foreach (var (_, otherRef) in allContainmentRefs)
            {
                if (string.Equals(otherRef.Id, reference.Id, StringComparison.Ordinal) ||
                    string.IsNullOrWhiteSpace(otherRef.ContainmentTagName))
                {
                    continue;
                }

                // If the two containment references have overlapping target hierarchies, moving an item
                // into this containment must remove the other containment tag.
                if (TargetsOverlap(package, reference.TargetClassId, otherRef.TargetClassId))
                {
                    competingTags.Add(otherRef.ContainmentTagName);
                }
            }
            competingTags.Sort(StringComparer.Ordinal);
        }

        var targetEffectiveAttrs = package.GetEffectiveAttributes(targetClass.Id)
            .ToDictionary(a => a.Id, StringComparer.Ordinal);

        var irLinkAttrs = new List<IrLinkAttribute>();
        if (reference.LinkAttributes is not null)
        {
            foreach (var la in reference.LinkAttributes)
            {
                var typeRef = ResolveTypeRef(la.TypeId, isNullable: false, rootNs, dataTypesById, enumsById);
                string? sourceAttrName = null;
                string? sourceGroupName = null;
                if (la.SourceTargetAttributeId is not null &&
                    targetEffectiveAttrs.TryGetValue(la.SourceTargetAttributeId, out var sourceAttr))
                {
                    sourceAttrName = sourceAttr.Name;
                    if (sourceAttr.ComponentGroupId is not null &&
                        groupsById.TryGetValue(sourceAttr.ComponentGroupId, out var grp))
                    {
                        sourceGroupName = grp.Name;
                    }
                }

                irLinkAttrs.Add(new IrLinkAttribute(
                    la.Id,
                    la.Name,
                    ToCamelCaseParameter(la.Name),
                    la.SerializationKey,
                    typeRef,
                    la.SourceTargetAttributeId,
                    sourceAttrName,
                    sourceGroupName));
            }
        }

        var uniqueByAttrs = new List<IrLinkAttribute>();
        if (reference.UniqueBy is not null)
        {
            var laById = irLinkAttrs.ToDictionary(l => l.Id, StringComparer.Ordinal);
            foreach (var id in reference.UniqueBy)
            {
                uniqueByAttrs.Add(laById[id]);
            }
        }

        return new IrReference(
            reference.Id,
            reference.Name,
            owner.Id,
            owner.Name,
            targetClass.Id,
            targetClass.Name,
            reference.Cardinality,
            reference.IsContainment,
            reference.ContainmentTagName,
            reference.ContainmentTagSerializationKey,
            competingTags,
            reference.DeletePolicy,
            reference.OppositeReferenceId,
            oppOwnerName,
            oppRefName,
            oppCard,
            reference.IsDerivedOpposite,
            reference.ReassignPolicy,
            reference.OppositeConflictPolicy,
            reference.IsUnique,
            reference.IsOrdered,
            reference.SerializationKey,
            reference.TargetFieldSerializationKey,
            irLinkAttrs,
            uniqueByAttrs,
            reference.DuplicateTargetPolicy);
    }

    private static bool TargetsOverlap(ModelPackage package, string classIdA, string classIdB) =>
        package.IsSameOrSubclassOf(classIdA, classIdB) || package.IsSameOrSubclassOf(classIdB, classIdA);

    private static List<string> ResolveMinimalConcreteMatches(ModelPackage package, ClassDefinition cls)
    {
        if (cls.IsMarker)
        {
            return [];
        }

        if (!cls.IsAbstract)
        {
            return [cls.Name];
        }

        var concreteSubs = package.GetSubclasses(cls.Id, includeSelf: false)
            .Where(c => !c.IsAbstract)
            .ToList();

        return FilterMinimalConcreteClasses(package, concreteSubs);
    }

    private static List<string> ResolveMinimalConcreteMatchesForMarker(ModelPackage package, ClassDefinition marker)
    {
        var applicableConcrete = package.GetApplicableClasses(marker.Id)
            .Where(c => !c.IsAbstract)
            .ToList();

        return FilterMinimalConcreteClasses(package, applicableConcrete);
    }

    private static List<string> FilterMinimalConcreteClasses(ModelPackage package, List<ClassDefinition> concreteClasses)
    {
        var ids = new HashSet<string>(concreteClasses.Select(c => c.Id), StringComparer.Ordinal);
        var minimal = new List<string>();
        foreach (var candidate in concreteClasses)
        {
            bool coveredByAncestor = package.GetAncestors(candidate.Id).Any(a => ids.Contains(a.Id));
            if (!coveredByAncestor)
            {
                minimal.Add(candidate.Name);
            }
        }
        return minimal;
    }

    private static IrTypeRef ResolveTypeRef(
        string typeId,
        bool isNullable,
        string rootNs,
        Dictionary<string, DataTypeDefinition> dataTypesById,
        Dictionary<string, EnumDefinition> enumsById)
    {
        if (dataTypesById.TryGetValue(typeId, out var dt))
        {
            string baseType = dt.PrimitiveKind switch
            {
                PrimitiveKind.String => "string",
                PrimitiveKind.Int32 => "int",
                PrimitiveKind.Int64 => "long",
                PrimitiveKind.Single => "float",
                PrimitiveKind.Double => "double",
                PrimitiveKind.Decimal => "decimal",
                PrimitiveKind.Boolean => "bool",
                PrimitiveKind.Byte => "byte",
                PrimitiveKind.Guid => "global::System.Guid",
                _ => throw new InvalidOperationException($"Unsupported PrimitiveKind '{dt.PrimitiveKind}'.")
            };

            string csType = isNullable ? $"{baseType}?" : baseType;
            return new IrTypeRef(dt.PrimitiveKind, null, null, isNullable, baseType, csType);
        }

        var en = enumsById[typeId];
        string qualifiedEnum = $"global::{rootNs}.{en.Name}";
        string enumType = isNullable ? $"{qualifiedEnum}?" : qualifiedEnum;
        return new IrTypeRef(null, en.Id, en.Name, isNullable, qualifiedEnum, enumType);
    }

    private static string? ResolveDefaultExpression(
        ModelValue? value,
        IrTypeRef typeRef,
        Dictionary<string, EnumDefinition> enumsById,
        string rootNs)
    {
        if (value is null)
        {
            return null;
        }

        if (typeRef.IsEnum)
        {
            var en = enumsById[typeRef.EnumId!];
            var member = en.Members.First(m => string.Equals(m.Id, value.StringValue, StringComparison.Ordinal));
            return $"global::{rootNs}.{en.Name}.{member.Name}";
        }

        return typeRef.PrimitiveKind switch
        {
            PrimitiveKind.String => EscapeCSharpStringLiteral(value.StringValue!),
            PrimitiveKind.Int32 => value.IntegerValue!.Value.ToString(CultureInfo.InvariantCulture),
            PrimitiveKind.Int64 => $"{value.IntegerValue!.Value.ToString(CultureInfo.InvariantCulture)}L",
            PrimitiveKind.Byte => $"(byte){value.IntegerValue!.Value.ToString(CultureInfo.InvariantCulture)}",
            PrimitiveKind.Single => value.Kind == ModelValueKind.Integer
                ? $"{value.IntegerValue!.Value.ToString(CultureInfo.InvariantCulture)}f"
                : $"{value.FloatValue!.Value.ToString("R", CultureInfo.InvariantCulture)}f",
            PrimitiveKind.Double => value.Kind == ModelValueKind.Integer
                ? $"{value.IntegerValue!.Value.ToString(CultureInfo.InvariantCulture)}d"
                : $"{value.FloatValue!.Value.ToString("R", CultureInfo.InvariantCulture)}d",
            PrimitiveKind.Decimal => value.Kind == ModelValueKind.Integer
                ? $"{value.IntegerValue!.Value.ToString(CultureInfo.InvariantCulture)}m"
                : $"{value.FloatValue!.Value.ToString("G", CultureInfo.InvariantCulture)}m",
            PrimitiveKind.Boolean => value.BooleanValue!.Value ? "true" : "false",
            PrimitiveKind.Guid => $"global::System.Guid.Parse({EscapeCSharpStringLiteral(value.StringValue!)})",
            _ => throw new InvalidOperationException($"Unsupported PrimitiveKind '{typeRef.PrimitiveKind}'.")
        };
    }

    internal static string EscapeCSharpStringLiteral(string value)
    {
        var sb = new StringBuilder(value.Length + 2);
        sb.Append('"');
        foreach (char ch in value)
        {
            switch (ch)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default: sb.Append(ch); break;
            }
        }
        sb.Append('"');
        return sb.ToString();
    }

    internal static string ToCamelCaseParameter(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return name;
        }

        string camel = char.ToLowerInvariant(name[0]) + name[1..];
        return CSharpKeywords.Contains(camel) ? "@" + camel : camel;
    }

    private static readonly HashSet<string> CSharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
        "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
        "void", "volatile", "while"
    };
}
