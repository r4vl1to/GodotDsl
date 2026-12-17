namespace Modeling.Core.Model;

public sealed class ReferenceDefinition
{
    public string Id { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string TargetClassId { get; set; } = string.Empty;

    public ReferenceCardinality Cardinality { get; set; }

    public bool IsContainment { get; set; }

    public string? ContainmentTagName { get; set; }

    public string? ContainmentTagSerializationKey { get; set; }

    public DeletePolicy DeletePolicy { get; set; }

    public string? OppositeReferenceId { get; set; }

    public bool IsDerivedOpposite { get; set; }

    public ReassignPolicy? ReassignPolicy { get; set; }

    public OppositeConflictPolicy? OppositeConflictPolicy { get; set; }

    public bool IsUnique { get; set; } = true;

    public bool IsOrdered { get; set; }

    public string? SerializationKey { get; set; }

    public string? TargetFieldSerializationKey { get; set; }

    public List<LinkAttributeDefinition>? LinkAttributes { get; set; }

    public List<string>? UniqueBy { get; set; }

    public DuplicateTargetPolicy? DuplicateTargetPolicy { get; set; }
}
