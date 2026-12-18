namespace Modeling.Edit.Diagram;

public sealed record DiagramHighlightState(
    string? SelectedClassId,
    IReadOnlySet<string> HighlightedEdgeIds,
    IReadOnlySet<string> DimmedEdgeIds,
    IReadOnlySet<string> RelatedClassIds)
{
    public bool HasSelection => !string.IsNullOrWhiteSpace(SelectedClassId);

    public bool IsEdgeHighlighted(string edgeId) =>
        !HasSelection || HighlightedEdgeIds.Contains(edgeId);

    public bool IsEdgeDimmed(string edgeId) =>
        HasSelection && DimmedEdgeIds.Contains(edgeId);

    public bool IsClassRelated(string classId) =>
        !HasSelection || RelatedClassIds.Contains(classId);
}

public static class DiagramHighlighter
{
    public static DiagramHighlightState Compute(DiagramSnapshot snapshot, string? selectedClassId)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        var highlightedEdges = new HashSet<string>(StringComparer.Ordinal);
        var dimmedEdges = new HashSet<string>(StringComparer.Ordinal);
        var relatedClasses = new HashSet<string>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(selectedClassId))
        {
            foreach (var edge in snapshot.Edges)
            {
                highlightedEdges.Add(edge.Id);
            }

            foreach (var node in snapshot.Nodes)
            {
                relatedClasses.Add(node.ClassId);
            }

            return new DiagramHighlightState(null, highlightedEdges, dimmedEdges, relatedClasses);
        }

        relatedClasses.Add(selectedClassId);

        foreach (var edge in snapshot.Edges)
        {
            bool incident =
                string.Equals(edge.FromClassId, selectedClassId, StringComparison.Ordinal) ||
                string.Equals(edge.ToClassId, selectedClassId, StringComparison.Ordinal);

            if (incident)
            {
                highlightedEdges.Add(edge.Id);
                relatedClasses.Add(edge.FromClassId);
                relatedClasses.Add(edge.ToClassId);
            }
            else
            {
                dimmedEdges.Add(edge.Id);
            }
        }

        return new DiagramHighlightState(selectedClassId, highlightedEdges, dimmedEdges, relatedClasses);
    }
}
