using Modeling.Edit.Layout;

namespace Modeling.Edit.Diagram;

public enum DiagramPortKind
{
    Inheritance = 0,
    Reference = 1,
    ContainmentReference = 2,
    DerivedReference = 3,
    MarkerAppliesTo = 4
}

public enum DiagramRowKind
{
    InheritanceHeader,
    ReferenceTargetHeader,
    Attribute,
    ValueRelation,
    Reference,
    MarkerTarget,
    EmptyHint
}

public enum DiagramEdgeKind
{
    Inheritance,
    Reference,
    ContainmentReference,
    DerivedReference,
    MarkerAppliesTo
}

public sealed record DiagramNodeRow(
    int SlotIndex,
    DiagramRowKind Kind,
    string Label,
    string? ElementId,
    bool HasLeftPort,
    DiagramPortKind? LeftPortKind,
    int? LeftPortIndex,
    bool HasRightPort,
    DiagramPortKind? RightPortKind,
    int? RightPortIndex);

public sealed record DiagramNodeView(
    string ClassId,
    string Name,
    string DisplayTitle,
    bool IsAbstract,
    bool IsMarker,
    string? BaseClassId,
    NodePosition Position,
    IReadOnlyList<DiagramNodeRow> Rows);

public sealed record DiagramEdgeView(
    string Id,
    DiagramEdgeKind Kind,
    string FromClassId,
    int FromPort,
    string ToClassId,
    int ToPort,
    string Label,
    string? ElementId);

public sealed record DiagramSnapshot(
    string PackageName,
    IReadOnlyList<DiagramNodeView> Nodes,
    IReadOnlyList<DiagramEdgeView> Edges);
