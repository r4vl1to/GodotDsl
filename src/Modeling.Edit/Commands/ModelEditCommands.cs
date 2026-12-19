using Modeling.Core.Model;
using Modeling.Edit.Layout;

namespace Modeling.Edit.Commands;

internal sealed class AddClassCommand : IEditCommand
{
    private readonly ModelPackage _package;
    private readonly DiagramLayout _layout;
    private readonly ClassDefinition _classDef;
    private readonly NodePosition _position;

    public AddClassCommand(ModelPackage package, DiagramLayout layout, ClassDefinition classDef, NodePosition position)
    {
        _package = package;
        _layout = layout;
        _classDef = classDef;
        _position = position;
        Description = $"Añadir clase '{classDef.Name}'";
    }

    public string Description { get; }

    public void Execute()
    {
        _package.Classes.Add(_classDef);
        _layout.Nodes[_classDef.Id] = _position;
    }

    public void Undo()
    {
        _package.Classes.Remove(_classDef);
        _layout.Nodes.Remove(_classDef.Id);
    }
}

internal sealed class RenameClassCommand : IEditCommand
{
    private readonly ClassDefinition _classDef;
    private readonly string _oldName;
    private readonly string _newName;

    public RenameClassCommand(ClassDefinition classDef, string newName)
    {
        _classDef = classDef;
        _oldName = classDef.Name;
        _newName = newName;
        Description = $"Renombrar clase '{_oldName}' a '{_newName}'";
    }

    public string Description { get; }

    public void Execute() => _classDef.Name = _newName;

    public void Undo() => _classDef.Name = _oldName;
}

internal sealed class SetClassBaseCommand : IEditCommand
{
    private readonly ClassDefinition _classDef;
    private readonly string? _oldBaseId;
    private readonly string? _newBaseId;

    public SetClassBaseCommand(ClassDefinition classDef, string? newBaseId, string? newBaseName)
    {
        _classDef = classDef;
        _oldBaseId = classDef.BaseClassId;
        _newBaseId = newBaseId;
        Description = newBaseName is null
            ? $"Quitar herencia de '{classDef.Name}'"
            : $"Hacer que '{classDef.Name}' herede de '{newBaseName}'";
    }

    public string Description { get; }

    public void Execute() => _classDef.BaseClassId = _newBaseId;

    public void Undo() => _classDef.BaseClassId = _oldBaseId;
}

internal sealed class SetClassAbstractCommand : IEditCommand
{
    private readonly ClassDefinition _classDef;
    private readonly bool _oldAbstract;
    private readonly bool _newAbstract;
    private readonly string? _oldTagKey;
    private readonly string? _newTagKey;

    public SetClassAbstractCommand(ClassDefinition classDef, bool newAbstract, string? newTagKey)
    {
        _classDef = classDef;
        _oldAbstract = classDef.IsAbstract;
        _newAbstract = newAbstract;
        _oldTagKey = classDef.TagSerializationKey;
        _newTagKey = newTagKey;
        Description = newAbstract
            ? $"Marcar '{classDef.Name}' como abstracta"
            : $"Marcar '{classDef.Name}' como concreta";
    }

    public string Description { get; }

    public void Execute()
    {
        _classDef.IsAbstract = _newAbstract;
        _classDef.TagSerializationKey = _newTagKey;
    }

    public void Undo()
    {
        _classDef.IsAbstract = _oldAbstract;
        _classDef.TagSerializationKey = _oldTagKey;
    }
}

internal sealed class RemoveClassEntryCommand : IEditCommand
{
    private readonly ModelPackage _package;
    private readonly DiagramLayout _layout;
    private readonly ClassDefinition _classDef;
    private readonly int _originalIndex;
    private readonly bool _hadPosition;
    private readonly NodePosition? _savedPosition;

    public RemoveClassEntryCommand(ModelPackage package, DiagramLayout layout, ClassDefinition classDef, int originalIndex)
    {
        _package = package;
        _layout = layout;
        _classDef = classDef;
        _originalIndex = originalIndex;
        _hadPosition = layout.Nodes.TryGetValue(classDef.Id, out var pos);
        _savedPosition = pos;
        Description = $"Borrar clase '{classDef.Name}'";
    }

    public string Description { get; }

    public void Execute()
    {
        _package.Classes.Remove(_classDef);
        _layout.Nodes.Remove(_classDef.Id);
    }

    public void Undo()
    {
        int insertIndex = Math.Clamp(_originalIndex, 0, _package.Classes.Count);
        _package.Classes.Insert(insertIndex, _classDef);
        if (_hadPosition && _savedPosition is not null)
        {
            _layout.Nodes[_classDef.Id] = _savedPosition;
        }
    }
}

internal sealed class RemoveApplicableClassIdCommand : IEditCommand
{
    private readonly ClassDefinition _markerClass;
    private readonly string _targetClassId;
    private readonly int _originalIndex;

    public RemoveApplicableClassIdCommand(ClassDefinition markerClass, string targetClassId, int originalIndex)
    {
        _markerClass = markerClass;
        _targetClassId = targetClassId;
        _originalIndex = originalIndex;
        Description = $"Quitar clase aplicable de marcadora '{markerClass.Name}'";
    }

    public string Description { get; }

    public void Execute()
    {
        _markerClass.ApplicableToClassIds?.Remove(_targetClassId);
    }

    public void Undo()
    {
        _markerClass.ApplicableToClassIds ??= [];
        int idx = Math.Clamp(_originalIndex, 0, _markerClass.ApplicableToClassIds.Count);
        _markerClass.ApplicableToClassIds.Insert(idx, _targetClassId);
    }
}

internal sealed class AddAttributeCommand : IEditCommand
{
    private readonly ClassDefinition _classDef;
    private readonly AttributeDefinition _attribute;
    private readonly ComponentGroupDefinition? _createdGroup;

    public AddAttributeCommand(
        ClassDefinition classDef,
        AttributeDefinition attribute,
        ComponentGroupDefinition? createdGroup)
    {
        _classDef = classDef;
        _attribute = attribute;
        _createdGroup = createdGroup;
        Description = $"Añadir dato '{attribute.Name}' en '{classDef.Name}'";
    }

    public string Description { get; }

    public void Execute()
    {
        if (_createdGroup is not null && !_classDef.ComponentGroups.Contains(_createdGroup))
        {
            _classDef.ComponentGroups.Add(_createdGroup);
        }

        _classDef.Attributes.Add(_attribute);
    }

    public void Undo()
    {
        _classDef.Attributes.Remove(_attribute);
        if (_createdGroup is not null)
        {
            _classDef.ComponentGroups.Remove(_createdGroup);
        }
    }
}

internal sealed class RenameAttributeCommand : IEditCommand
{
    private readonly AttributeDefinition _attribute;
    private readonly string _oldName;
    private readonly string _newName;

    public RenameAttributeCommand(ClassDefinition owner, AttributeDefinition attribute, string newName)
    {
        _attribute = attribute;
        _oldName = attribute.Name;
        _newName = newName;
        Description = $"Renombrar dato '{owner.Name}.{_oldName}' a '{_newName}'";
    }

    public string Description { get; }

    public void Execute() => _attribute.Name = _newName;

    public void Undo() => _attribute.Name = _oldName;
}

internal sealed class UpdateAttributeCommand : IEditCommand
{
    private readonly AttributeDefinition _attribute;
    private readonly string _oldTypeId;
    private readonly bool _oldNullable;
    private readonly ModelValue? _oldDefaultValue;
    private readonly string _newTypeId;
    private readonly bool _newNullable;
    private readonly ModelValue? _newDefaultValue;

    public UpdateAttributeCommand(
        ClassDefinition owner,
        AttributeDefinition attribute,
        string newTypeId,
        bool newNullable,
        ModelValue? newDefaultValue)
    {
        _attribute = attribute;
        _oldTypeId = attribute.TypeId;
        _oldNullable = attribute.IsNullable;
        _oldDefaultValue = attribute.DefaultValue;
        _newTypeId = newTypeId;
        _newNullable = newNullable;
        _newDefaultValue = newDefaultValue;
        Description = $"Editar dato '{owner.Name}.{attribute.Name}'";
    }

    public string Description { get; }

    public void Execute()
    {
        _attribute.TypeId = _newTypeId;
        _attribute.IsNullable = _newNullable;
        _attribute.DefaultValue = _newDefaultValue;
    }

    public void Undo()
    {
        _attribute.TypeId = _oldTypeId;
        _attribute.IsNullable = _oldNullable;
        _attribute.DefaultValue = _oldDefaultValue;
    }
}

internal sealed class RemoveAttributeEntryCommand : IEditCommand
{
    private readonly ClassDefinition _owner;
    private readonly AttributeDefinition _attribute;
    private readonly int _originalIndex;

    public RemoveAttributeEntryCommand(ClassDefinition owner, AttributeDefinition attribute, int originalIndex)
    {
        _owner = owner;
        _attribute = attribute;
        _originalIndex = originalIndex;
        Description = $"Borrar dato '{owner.Name}.{attribute.Name}'";
    }

    public string Description { get; }

    public void Execute() => _owner.Attributes.Remove(_attribute);

    public void Undo()
    {
        int idx = Math.Clamp(_originalIndex, 0, _owner.Attributes.Count);
        _owner.Attributes.Insert(idx, _attribute);
    }
}

internal sealed class ClearLinkAttributeSourceCommand : IEditCommand
{
    private readonly LinkAttributeDefinition _linkAttribute;
    private readonly string? _oldSourceAttrId;

    public ClearLinkAttributeSourceCommand(LinkAttributeDefinition linkAttribute)
    {
        _linkAttribute = linkAttribute;
        _oldSourceAttrId = linkAttribute.SourceTargetAttributeId;
        Description = $"Desvincular atributo de enlace '{linkAttribute.Name}'";
    }

    public string Description { get; }

    public void Execute() => _linkAttribute.SourceTargetAttributeId = null;

    public void Undo() => _linkAttribute.SourceTargetAttributeId = _oldSourceAttrId;
}

internal sealed class AddReferenceCommand : IEditCommand
{
    private readonly ClassDefinition _owner;
    private readonly ReferenceDefinition _reference;

    public AddReferenceCommand(ClassDefinition owner, ReferenceDefinition reference)
    {
        _owner = owner;
        _reference = reference;
        Description = $"Añadir enlace '{reference.Name}' en '{owner.Name}'";
    }

    public string Description { get; }

    public void Execute() => _owner.References.Add(_reference);

    public void Undo() => _owner.References.Remove(_reference);
}

internal sealed class RenameReferenceCommand : IEditCommand
{
    private readonly ReferenceDefinition _reference;
    private readonly string _oldName;
    private readonly string _newName;

    public RenameReferenceCommand(ClassDefinition owner, ReferenceDefinition reference, string newName)
    {
        _reference = reference;
        _oldName = reference.Name;
        _newName = newName;
        Description = $"Renombrar enlace '{owner.Name}.{_oldName}' a '{_newName}'";
    }

    public string Description { get; }

    public void Execute() => _reference.Name = _newName;

    public void Undo() => _reference.Name = _oldName;
}

internal sealed record ReferenceStateSnapshot(
    string TargetClassId,
    ReferenceCardinality Cardinality,
    bool IsContainment,
    string? ContainmentTagName,
    string? ContainmentTagSerializationKey,
    DeletePolicy DeletePolicy,
    string? OppositeReferenceId,
    bool IsDerivedOpposite,
    ReassignPolicy? ReassignPolicy,
    OppositeConflictPolicy? OppositeConflictPolicy,
    bool IsUnique,
    bool IsOrdered,
    string? SerializationKey,
    string? TargetFieldSerializationKey,
    List<LinkAttributeDefinition>? LinkAttributes,
    List<string>? UniqueBy,
    DuplicateTargetPolicy? DuplicateTargetPolicy)
{
    public static ReferenceStateSnapshot Capture(ReferenceDefinition r) => new(
        r.TargetClassId,
        r.Cardinality,
        r.IsContainment,
        r.ContainmentTagName,
        r.ContainmentTagSerializationKey,
        r.DeletePolicy,
        r.OppositeReferenceId,
        r.IsDerivedOpposite,
        r.ReassignPolicy,
        r.OppositeConflictPolicy,
        r.IsUnique,
        r.IsOrdered,
        r.SerializationKey,
        r.TargetFieldSerializationKey,
        r.LinkAttributes is null ? null : new List<LinkAttributeDefinition>(r.LinkAttributes),
        r.UniqueBy is null ? null : new List<string>(r.UniqueBy),
        r.DuplicateTargetPolicy);

    public void ApplyTo(ReferenceDefinition r)
    {
        r.TargetClassId = TargetClassId;
        r.Cardinality = Cardinality;
        r.IsContainment = IsContainment;
        r.ContainmentTagName = ContainmentTagName;
        r.ContainmentTagSerializationKey = ContainmentTagSerializationKey;
        r.DeletePolicy = DeletePolicy;
        r.OppositeReferenceId = OppositeReferenceId;
        r.IsDerivedOpposite = IsDerivedOpposite;
        r.ReassignPolicy = ReassignPolicy;
        r.OppositeConflictPolicy = OppositeConflictPolicy;
        r.IsUnique = IsUnique;
        r.IsOrdered = IsOrdered;
        r.SerializationKey = SerializationKey;
        r.TargetFieldSerializationKey = TargetFieldSerializationKey;
        r.LinkAttributes = LinkAttributes is null ? null : new List<LinkAttributeDefinition>(LinkAttributes);
        r.UniqueBy = UniqueBy is null ? null : new List<string>(UniqueBy);
        r.DuplicateTargetPolicy = DuplicateTargetPolicy;
    }
}

internal sealed class UpdateReferenceStateCommand : IEditCommand
{
    private readonly ReferenceDefinition _reference;
    private readonly ReferenceStateSnapshot _before;
    private readonly ReferenceStateSnapshot _after;

    public UpdateReferenceStateCommand(
        string description,
        ReferenceDefinition reference,
        ReferenceStateSnapshot before,
        ReferenceStateSnapshot after)
    {
        Description = description;
        _reference = reference;
        _before = before;
        _after = after;
    }

    public string Description { get; }

    public void Execute() => _after.ApplyTo(_reference);

    public void Undo() => _before.ApplyTo(_reference);
}

internal sealed class RemoveReferenceEntryCommand : IEditCommand
{
    private readonly ClassDefinition _owner;
    private readonly ReferenceDefinition _reference;
    private readonly int _originalIndex;

    public RemoveReferenceEntryCommand(ClassDefinition owner, ReferenceDefinition reference, int originalIndex)
    {
        _owner = owner;
        _reference = reference;
        _originalIndex = originalIndex;
        Description = $"Borrar enlace '{owner.Name}.{reference.Name}'";
    }

    public string Description { get; }

    public void Execute() => _owner.References.Remove(_reference);

    public void Undo()
    {
        int idx = Math.Clamp(_originalIndex, 0, _owner.References.Count);
        _owner.References.Insert(idx, _reference);
    }
}

internal sealed class ClearOppositeLinkCommand : IEditCommand
{
    private readonly ReferenceDefinition _oppositeReference;
    private readonly string? _oldOppositeId;
    private readonly OppositeConflictPolicy? _oldConflictPolicy;

    public ClearOppositeLinkCommand(ReferenceDefinition oppositeReference)
    {
        _oppositeReference = oppositeReference;
        _oldOppositeId = oppositeReference.OppositeReferenceId;
        _oldConflictPolicy = oppositeReference.OppositeConflictPolicy;
        Description = $"Desvincular enlace opuesto '{oppositeReference.Name}'";
    }

    public string Description { get; }

    public void Execute()
    {
        _oppositeReference.OppositeReferenceId = null;
        _oppositeReference.OppositeConflictPolicy = null;
    }

    public void Undo()
    {
        _oppositeReference.OppositeReferenceId = _oldOppositeId;
        _oppositeReference.OppositeConflictPolicy = _oldConflictPolicy;
    }
}

public sealed class MoveClassCommand : IEditCommand
{
    private readonly DiagramLayout _layout;
    private readonly string _classId;
    private readonly NodePosition _oldPosition;
    private NodePosition _newPosition;
    private bool _mergeSealed;

    public MoveClassCommand(
        DiagramLayout layout,
        string classId,
        string className,
        NodePosition oldPosition,
        NodePosition newPosition)
    {
        _layout = layout;
        _classId = classId;
        _oldPosition = oldPosition;
        _newPosition = newPosition;
        Description = $"Mover clase '{className}'";
    }

    public string Description { get; }

    public bool IsNoOp =>
        MathF.Abs(_oldPosition.X - _newPosition.X) < 0.01f &&
        MathF.Abs(_oldPosition.Y - _newPosition.Y) < 0.01f;

    public bool CanMergeWith(string classId) =>
        !_mergeSealed && string.Equals(_classId, classId, StringComparison.Ordinal);

    public void SealMerge() => _mergeSealed = true;

    public void UpdateTarget(NodePosition newPosition)
    {
        _newPosition = newPosition;
        _layout.Nodes[_classId] = _newPosition;
    }

    public void Execute() => _layout.Nodes[_classId] = _newPosition;

    public void Undo() => _layout.Nodes[_classId] = _oldPosition;
}

internal sealed class ReplaceLayoutCommand : IEditCommand
{
    private readonly DiagramLayout _layout;
    private readonly Dictionary<string, NodePosition> _oldNodes;
    private readonly Dictionary<string, NodePosition> _newNodes;

    public ReplaceLayoutCommand(
        DiagramLayout layout,
        Dictionary<string, NodePosition> oldNodes,
        Dictionary<string, NodePosition> newNodes)
    {
        _layout = layout;
        _oldNodes = new Dictionary<string, NodePosition>(oldNodes, StringComparer.Ordinal);
        _newNodes = new Dictionary<string, NodePosition>(newNodes, StringComparer.Ordinal);
        Description = "Reorganizar diagrama";
    }

    public string Description { get; }

    public void Execute()
    {
        _layout.Nodes.Clear();
        foreach (var (id, pos) in _newNodes)
        {
            _layout.Nodes[id] = pos;
        }
    }

    public void Undo()
    {
        _layout.Nodes.Clear();
        foreach (var (id, pos) in _oldNodes)
        {
            _layout.Nodes[id] = pos;
        }
    }
}
