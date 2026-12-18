using System.Globalization;
using Modeling.Core.Model;
using Modeling.Edit.Help;
using Modeling.Edit.Layout;

namespace Modeling.Edit.Diagram;

public static class DiagramProjection
{
    public const int InheritanceInputPort = 0;
    public const int InheritanceOutputPort = 0;
    public const int ReferenceTargetInputPort = 1;

    public static DiagramSnapshot Build(ModelDocument document, DiagramLayout layout)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(layout);

        var package = document.Package ?? new ModelPackage();
        var effectiveLayout = AutoLayoutCalculator.EnsurePositions(package, layout);
        return BuildCore(package, effectiveLayout);
    }

    internal static DiagramSnapshot BuildWithoutLayoutRecalc(ModelDocument document, DiagramLayout layout)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(layout);

        var package = document.Package ?? new ModelPackage();
        return BuildCore(package, layout);
    }

    private static DiagramSnapshot BuildCore(ModelPackage package, DiagramLayout effectiveLayout)
    {

        var classesById = new Dictionary<string, ClassDefinition>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            if (!string.IsNullOrEmpty(cls.Id))
            {
                classesById.TryAdd(cls.Id, cls);
            }
        }

        var typeNamesById = BuildTypeNameLookup(package);
        var enumMembersById = BuildEnumMemberLookup(package);

        var nodes = new List<DiagramNodeView>(package.Classes.Count);
        var edges = new List<DiagramEdgeView>();

        foreach (var cls in package.Classes)
        {
            if (string.IsNullOrEmpty(cls.Id))
            {
                continue;
            }

            var rows = new List<DiagramNodeRow>();
            int nextSlot = 0;
            int nextLeftPort = 0;
            int nextRightPort = 0;

            // Slot 0: Inheritance header (left port 0 = inherits from base; right port 0 = inherited by subclasses)
            string inheritanceText = BuildInheritanceHeaderText(cls, classesById);
            rows.Add(new DiagramNodeRow(
                SlotIndex: nextSlot++,
                Kind: DiagramRowKind.InheritanceHeader,
                Label: inheritanceText,
                ElementId: cls.Id,
                HasLeftPort: true,
                LeftPortKind: DiagramPortKind.Inheritance,
                LeftPortIndex: nextLeftPort++,
                HasRightPort: true,
                RightPortKind: DiagramPortKind.Inheritance,
                RightPortIndex: nextRightPort++));

            // Slot 1: Reference / Marker incoming target port (left port 1)
            rows.Add(new DiagramNodeRow(
                SlotIndex: nextSlot++,
                Kind: DiagramRowKind.ReferenceTargetHeader,
                Label: cls.IsMarker ? "Etiqueta (marcadora)" : "Referencias entrantes",
                ElementId: cls.Id,
                HasLeftPort: true,
                LeftPortKind: DiagramPortKind.Reference,
                LeftPortIndex: nextLeftPort++,
                HasRightPort: false,
                RightPortKind: null,
                RightPortIndex: null));

            // Attributes (no ports)
            if (!cls.IsMarker && cls.Attributes.Count == 0)
            {
                rows.Add(new DiagramNodeRow(
                    SlotIndex: nextSlot++,
                    Kind: DiagramRowKind.EmptyHint,
                    Label: EditorCopy.NodeEmptyAttributesHint,
                    ElementId: cls.Id,
                    HasLeftPort: false,
                    LeftPortKind: null,
                    LeftPortIndex: null,
                    HasRightPort: false,
                    RightPortKind: null,
                    RightPortIndex: null));
            }
            else
            {
                foreach (var attr in cls.Attributes)
                {
                    rows.Add(new DiagramNodeRow(
                        SlotIndex: nextSlot++,
                        Kind: DiagramRowKind.Attribute,
                        Label: FormatAttribute(attr, typeNamesById, enumMembersById),
                        ElementId: attr.Id,
                        HasLeftPort: false,
                        LeftPortKind: null,
                        LeftPortIndex: null,
                        HasRightPort: false,
                        RightPortKind: null,
                        RightPortIndex: null));
                }
            }

            // ValueRelations (read-only summary, no ports)
            foreach (var vrel in cls.ValueRelations)
            {
                rows.Add(new DiagramNodeRow(
                    SlotIndex: nextSlot++,
                    Kind: DiagramRowKind.ValueRelation,
                    Label: FormatValueRelation(vrel, typeNamesById),
                    ElementId: vrel.Id,
                    HasLeftPort: false,
                    LeftPortKind: null,
                    LeftPortIndex: null,
                    HasRightPort: false,
                    RightPortKind: null,
                    RightPortIndex: null));
            }

            // Outgoing references (each gets its own right output port)
            if (!cls.IsMarker && cls.References.Count == 0)
            {
                rows.Add(new DiagramNodeRow(
                    SlotIndex: nextSlot++,
                    Kind: DiagramRowKind.EmptyHint,
                    Label: EditorCopy.NodeEmptyReferencesHint,
                    ElementId: cls.Id,
                    HasLeftPort: false,
                    LeftPortKind: null,
                    LeftPortIndex: null,
                    HasRightPort: false,
                    RightPortKind: null,
                    RightPortIndex: null));
            }

            foreach (var reference in cls.References)
            {
                var (edgeKind, portKind) = ClassifyReference(reference);
                int outPort = nextRightPort++;
                string label = FormatReference(reference, classesById);

                rows.Add(new DiagramNodeRow(
                    SlotIndex: nextSlot++,
                    Kind: DiagramRowKind.Reference,
                    Label: label,
                    ElementId: reference.Id,
                    HasLeftPort: false,
                    LeftPortKind: null,
                    LeftPortIndex: null,
                    HasRightPort: true,
                    RightPortKind: portKind,
                    RightPortIndex: outPort));

                if (!string.IsNullOrEmpty(reference.TargetClassId) && classesById.ContainsKey(reference.TargetClassId))
                {
                    edges.Add(new DiagramEdgeView(
                        Id: $"ref:{reference.Id}",
                        Kind: edgeKind,
                        FromClassId: cls.Id,
                        FromPort: outPort,
                        ToClassId: reference.TargetClassId,
                        ToPort: ReferenceTargetInputPort,
                        Label: $"{reference.Name} [{FormatCardinality(reference.Cardinality)}]",
                        ElementId: reference.Id));
                }
            }

            // Marker applicability rows (each gets a right output port to its applicable class)
            if (cls.IsMarker && cls.ApplicableToClassIds is not null)
            {
                foreach (var applicableId in cls.ApplicableToClassIds)
                {
                    int outPort = nextRightPort++;
                    string targetName = classesById.TryGetValue(applicableId, out var targetCls)
                        ? targetCls.Name
                        : applicableId;

                    rows.Add(new DiagramNodeRow(
                        SlotIndex: nextSlot++,
                        Kind: DiagramRowKind.MarkerTarget,
                        Label: $"Aplica a: {targetName}",
                        ElementId: cls.Id,
                        HasLeftPort: false,
                        LeftPortKind: null,
                        LeftPortIndex: null,
                        HasRightPort: true,
                        RightPortKind: DiagramPortKind.MarkerAppliesTo,
                        RightPortIndex: outPort));

                    if (classesById.ContainsKey(applicableId))
                    {
                        edges.Add(new DiagramEdgeView(
                            Id: $"mkr:{cls.Id}->{applicableId}",
                            Kind: DiagramEdgeKind.MarkerAppliesTo,
                            FromClassId: cls.Id,
                            FromPort: outPort,
                            ToClassId: applicableId,
                            ToPort: ReferenceTargetInputPort,
                            Label: "aplica a",
                            ElementId: cls.Id));
                    }
                }
            }

            // Inheritance edge: BaseClass (right port 0) -> SubClass (left port 0)
            if (!string.IsNullOrEmpty(cls.BaseClassId) && classesById.ContainsKey(cls.BaseClassId))
            {
                edges.Add(new DiagramEdgeView(
                    Id: $"inh:{cls.BaseClassId}->{cls.Id}",
                    Kind: DiagramEdgeKind.Inheritance,
                    FromClassId: cls.BaseClassId,
                    FromPort: InheritanceOutputPort,
                    ToClassId: cls.Id,
                    ToPort: InheritanceInputPort,
                    Label: "hereda",
                    ElementId: cls.Id));
            }

            var position = effectiveLayout.Nodes.TryGetValue(cls.Id, out var pos)
                ? pos
                : new NodePosition(AutoLayoutCalculator.StartX, AutoLayoutCalculator.StartY);

            nodes.Add(new DiagramNodeView(
                ClassId: cls.Id,
                Name: cls.Name,
                DisplayTitle: FormatClassTitle(cls),
                IsAbstract: cls.IsAbstract,
                IsMarker: cls.IsMarker,
                BaseClassId: cls.BaseClassId,
                Position: position,
                Rows: rows));
        }

        return new DiagramSnapshot(package.Name, nodes, edges);
    }

    public static string FormatCardinality(ReferenceCardinality cardinality) => cardinality switch
    {
        ReferenceCardinality.One => "1",
        ReferenceCardinality.ZeroOrOne => "0..1",
        ReferenceCardinality.ZeroOrMany => "0..*",
        ReferenceCardinality.OneOrMany => "1..*",
        _ => cardinality.ToString()
    };

    private static string FormatClassTitle(ClassDefinition cls)
    {
        if (cls.IsMarker)
        {
            return $"{cls.Name} [Marcadora]";
        }

        if (cls.IsAbstract)
        {
            return $"{cls.Name} [Abstracta]";
        }

        return cls.Name;
    }

    private static string BuildInheritanceHeaderText(
        ClassDefinition cls,
        Dictionary<string, ClassDefinition> classesById)
    {
        if (cls.IsMarker)
        {
            return "Herencia: (marcadora)";
        }

        if (string.IsNullOrEmpty(cls.BaseClassId))
        {
            return "Herencia: clase raíz";
        }

        string baseName = classesById.TryGetValue(cls.BaseClassId, out var baseClass)
            ? baseClass.Name
            : cls.BaseClassId;

        return $"Hereda de: {baseName}";
    }

    private static (DiagramEdgeKind EdgeKind, DiagramPortKind PortKind) ClassifyReference(ReferenceDefinition reference)
    {
        if (reference.IsContainment)
        {
            return (DiagramEdgeKind.ContainmentReference, DiagramPortKind.ContainmentReference);
        }

        if (reference.IsDerivedOpposite)
        {
            return (DiagramEdgeKind.DerivedReference, DiagramPortKind.DerivedReference);
        }

        return (DiagramEdgeKind.Reference, DiagramPortKind.Reference);
    }

    private static string FormatAttribute(
        AttributeDefinition attr,
        Dictionary<string, string> typeNamesById,
        Dictionary<string, string> enumMembersById)
    {
        string typeName = typeNamesById.TryGetValue(attr.TypeId, out var resolved)
            ? resolved
            : attr.TypeId;

        if (attr.IsNullable)
        {
            typeName += "?";
        }

        string baseText = $"• {attr.Name} : {typeName}";
        if (attr.DefaultValue is null)
        {
            return baseText;
        }

        string formattedDefault = FormatModelValue(attr.DefaultValue, enumMembersById);
        return $"{baseText} = {formattedDefault}";
    }

    private static string FormatValueRelation(
        ValueRelationDefinition vrel,
        Dictionary<string, string> typeNamesById)
    {
        var keyAttr = vrel.Attributes.FirstOrDefault(a =>
            string.Equals(a.Id, vrel.KeyAttributeId, StringComparison.Ordinal));
        var otherAttrs = vrel.Attributes
            .Where(a => !string.Equals(a.Id, vrel.KeyAttributeId, StringComparison.Ordinal))
            .Select(a => $"{a.Name}: {(typeNamesById.TryGetValue(a.TypeId, out var tn) ? tn : a.TypeId)}");

        string keyPart = keyAttr is null
            ? vrel.KeyAttributeId
            : $"{keyAttr.Name}: {(typeNamesById.TryGetValue(keyAttr.TypeId, out var kt) ? kt : keyAttr.TypeId)}";

        string valuesPart = string.Join(", ", otherAttrs);
        return string.IsNullOrEmpty(valuesPart)
            ? $"≡ {vrel.Name} [{keyPart}]"
            : $"≡ {vrel.Name} [{keyPart}] → ({valuesPart})";
    }

    private static string FormatReference(
        ReferenceDefinition reference,
        Dictionary<string, ClassDefinition> classesById)
    {
        string targetName = classesById.TryGetValue(reference.TargetClassId, out var target)
            ? target.Name
            : reference.TargetClassId;
        string card = FormatCardinality(reference.Cardinality);

        if (reference.IsContainment)
        {
            return $"◆ {reference.Name} : {targetName} [{card}] (contiene)";
        }

        if (reference.IsDerivedOpposite)
        {
            return $"⇢ {reference.Name} : {targetName} [{card}] (derivada)";
        }

        return $"→ {reference.Name} : {targetName} [{card}]";
    }

    private static string FormatModelValue(ModelValue value, Dictionary<string, string> enumMembersById)
    {
        return value.Kind switch
        {
            ModelValueKind.Boolean => value.BooleanValue == true ? "true" : "false",
            ModelValueKind.Integer => (value.IntegerValue ?? 0).ToString(CultureInfo.InvariantCulture),
            ModelValueKind.Float => (value.FloatValue ?? 0d).ToString("G", CultureInfo.InvariantCulture),
            ModelValueKind.String => FormatStringOrEnumValue(value.StringValue ?? string.Empty, enumMembersById),
            _ => string.Empty
        };
    }

    private static string FormatStringOrEnumValue(string raw, Dictionary<string, string> enumMembersById)
    {
        if (enumMembersById.TryGetValue(raw, out var enumMemberName))
        {
            return enumMemberName;
        }

        return $"\"{raw}\"";
    }

    private static Dictionary<string, string> BuildTypeNameLookup(ModelPackage package)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var dt in package.DataTypes)
        {
            if (!string.IsNullOrEmpty(dt.Id))
            {
                map.TryAdd(dt.Id, dt.Name);
            }
        }

        foreach (var en in package.Enums)
        {
            if (!string.IsNullOrEmpty(en.Id))
            {
                map.TryAdd(en.Id, en.Name);
            }
        }

        return map;
    }

    private static Dictionary<string, string> BuildEnumMemberLookup(ModelPackage package)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var en in package.Enums)
        {
            foreach (var member in en.Members)
            {
                if (!string.IsNullOrEmpty(member.Id))
                {
                    map.TryAdd(member.Id, member.Name);
                }
            }
        }

        return map;
    }
}
