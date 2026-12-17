using Modeling.Core.Model;
using Modeling.Core.Validation;
using Modeling.Generation.Config;
using Modeling.Generation.Validation;

namespace Modeling.Generation.Profiles;

public static class FrifloProfileValidationCodes
{
    public const string ComponentSlotLimitExceeded = "FRIFLO_COMPONENT_LIMIT_EXCEEDED";
    public const string ComponentSlotLimitNear = "FRIFLO_COMPONENT_LIMIT_NEAR";
    public const string TagSlotLimitExceeded = "FRIFLO_TAG_LIMIT_EXCEEDED";
    public const string TagSlotLimitNear = "FRIFLO_TAG_LIMIT_NEAR";
    public const string RelationCardinalityHigh = "FRIFLO_RELATION_CARDINALITY_HIGH";
    public const string RelationHintInvalid = "FRIFLO_RELATION_HINT_INVALID";
    public const string LinkRelationSemanticsUnsupported = "FRIFLO_LINK_RELATION_SEMANTICS_UNSUPPORTED";
}

/// <summary>
/// Profile-specific validation rules for Friflo.Engine.ECS 3.6.0.
/// Enforces EntitySchema 256-slot limits (components + links + relations + Friflo internals,
/// and tags + containment tags + Friflo internals), O(N) relation cardinality hints, and
/// ILinkRelation uniqueness/ordering constraints.
/// </summary>
public sealed class FrifloProfileValidator : IProfileValidator
{
    public const int MaxComponentSlots = 256;
    public const int MaxTagSlots = 256;
    public const int WarningSlotThreshold = 220;

    /// <summary>
    /// Internal component slots reserved by Friflo.Engine.ECS 3.6.0 in EntitySchema
    /// (verified against EntityStore.GetEntitySchema() in tests).
    /// </summary>
    public const int FrifloInternalComponentSlots = 8;

    /// <summary>
    /// Internal tag slots reserved by Friflo.Engine.ECS 3.6.0 in EntitySchema
    /// (verified against EntityStore.GetEntitySchema() in tests).
    /// </summary>
    public const int FrifloInternalTagSlots = 1;

    /// <summary>Recommended upper bound for O(N) ILinkRelation / IRelation entries per entity.</summary>
    public const int RecommendedMaxRelationsPerEntity = 100;

    public GenerationTarget Target => GenerationTarget.FrifloEcs;

    public IReadOnlyList<ValidationDiagnostic> Validate(ModelDocument document, GenModelDocument genModel)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(genModel);

        var diagnostics = new List<ValidationDiagnostic>();
        var package = document.Package;
        if (package is null)
        {
            return diagnostics;
        }

        int userComponentSlots = 0;
        int userTagSlots = 0;
        var relationElementsById = new Dictionary<string, (string Kind, string OwnerName, string Name)>(StringComparer.Ordinal);

        foreach (var cls in package.Classes)
        {
            if (!cls.IsAbstract)
            {
                userTagSlots++;
            }

            userComponentSlots += cls.ComponentGroups.Count;

            foreach (var reference in cls.References)
            {
                if (reference.IsContainment)
                {
                    userTagSlots++;
                    continue;
                }

                if (reference.IsDerivedOpposite)
                {
                    continue;
                }

                // Non-containment, non-derived references consume 1 component slot (ILinkComponent or ILinkRelation).
                userComponentSlots++;

                if (reference.Cardinality is ReferenceCardinality.ZeroOrMany or ReferenceCardinality.OneOrMany)
                {
                    relationElementsById[reference.Id] = ("Reference", cls.Name, reference.Name);

                    if (!reference.IsUnique || reference.IsOrdered)
                    {
                        diagnostics.Add(new ValidationDiagnostic(
                            ValidationSeverity.Error,
                            FrifloProfileValidationCodes.LinkRelationSemanticsUnsupported,
                            $"Reference '{cls.Name}.{reference.Name}' declares IsUnique={reference.IsUnique}, IsOrdered={reference.IsOrdered}, which is not supported by Friflo ILinkRelation (always unique and unordered).",
                            reference.Id,
                            "Reference",
                            reference.Name));
                    }
                }
            }

            foreach (var vrel in cls.ValueRelations)
            {
                userComponentSlots++;
                relationElementsById[vrel.Id] = ("ValueRelation", cls.Name, vrel.Name);
            }
        }

        int totalComponentSlots = userComponentSlots + FrifloInternalComponentSlots;
        if (totalComponentSlots > MaxComponentSlots)
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                FrifloProfileValidationCodes.ComponentSlotLimitExceeded,
                $"Friflo EntitySchema component slot limit exceeded: {userComponentSlots} user types + {FrifloInternalComponentSlots} Friflo internal slots = {totalComponentSlots} (maximum {MaxComponentSlots}).",
                package.Id,
                "Package",
                package.Name));
        }
        else if (totalComponentSlots > WarningSlotThreshold)
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Warning,
                FrifloProfileValidationCodes.ComponentSlotLimitNear,
                $"Approaching Friflo EntitySchema component slot limit: {totalComponentSlots}/{MaxComponentSlots} slots used ({userComponentSlots} user + {FrifloInternalComponentSlots} internal).",
                package.Id,
                "Package",
                package.Name));
        }

        int totalTagSlots = userTagSlots + FrifloInternalTagSlots;
        if (totalTagSlots > MaxTagSlots)
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                FrifloProfileValidationCodes.TagSlotLimitExceeded,
                $"Friflo EntitySchema tag slot limit exceeded: {userTagSlots} user tags + {FrifloInternalTagSlots} Friflo internal slot = {totalTagSlots} (maximum {MaxTagSlots}).",
                package.Id,
                "Package",
                package.Name));
        }
        else if (totalTagSlots > WarningSlotThreshold)
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Warning,
                FrifloProfileValidationCodes.TagSlotLimitNear,
                $"Approaching Friflo EntitySchema tag slot limit: {totalTagSlots}/{MaxTagSlots} slots used ({userTagSlots} user + {FrifloInternalTagSlots} internal).",
                package.Id,
                "Package",
                package.Name));
        }

        if (genModel.ExpectedMaxRelations is not null)
        {
            foreach (var (elementId, expectedCount) in genModel.ExpectedMaxRelations.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            {
                if (!relationElementsById.TryGetValue(elementId, out var info))
                {
                    diagnostics.Add(new ValidationDiagnostic(
                        ValidationSeverity.Warning,
                        FrifloProfileValidationCodes.RelationHintInvalid,
                        $"expectedMaxRelations hint references '{elementId}', which is not a multi-valued Reference or ValueRelation in package '{package.Name}'.",
                        elementId,
                        "GenModel"));
                    continue;
                }

                if (expectedCount <= 0)
                {
                    diagnostics.Add(new ValidationDiagnostic(
                        ValidationSeverity.Warning,
                        FrifloProfileValidationCodes.RelationHintInvalid,
                        $"expectedMaxRelations hint for '{info.OwnerName}.{info.Name}' has non-positive value {expectedCount}.",
                        elementId,
                        info.Kind,
                        info.Name));
                    continue;
                }

                if (expectedCount > RecommendedMaxRelationsPerEntity)
                {
                    diagnostics.Add(new ValidationDiagnostic(
                        ValidationSeverity.Warning,
                        FrifloProfileValidationCodes.RelationCardinalityHigh,
                        $"{info.Kind} '{info.OwnerName}.{info.Name}' expects up to {expectedCount} entries per entity; Friflo ILinkRelation/IRelation operations scale as O(N) (recommended <= {RecommendedMaxRelationsPerEntity}).",
                        elementId,
                        info.Kind,
                        info.Name));
                }
            }
        }

        return diagnostics;
    }
}
