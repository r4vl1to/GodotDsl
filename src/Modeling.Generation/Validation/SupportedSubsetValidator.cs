using Modeling.Core.Model;
using Modeling.Core.Validation;
using Modeling.Generation.Config;

namespace Modeling.Generation.Validation;

/// <summary>
/// Enforces the v1 Phase 2 scoped M2 subset (pilot + the 3 Gate changes).
/// Any M2 feature outside this subset produces an explicit blocking error so no partial code is ever emitted.
/// </summary>
public static class SupportedSubsetValidator
{
    public static IReadOnlyList<ValidationDiagnostic> Validate(ModelDocument document, GenModelDocument genModel)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(genModel);

        var diagnostics = new List<ValidationDiagnostic>();
        var package = document.Package;
        if (package is null)
        {
            return diagnostics;
        }

        CheckIdentifier(package.Name, package.Id, "Package", diagnostics);

        var classesById = package.Classes.ToDictionary(c => c.Id, StringComparer.Ordinal);
        var refsById = new Dictionary<string, (ClassDefinition Owner, ReferenceDefinition Reference)>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            foreach (var reference in cls.References)
            {
                refsById.TryAdd(reference.Id, (cls, reference));
            }
        }

        foreach (var en in package.Enums)
        {
            CheckIdentifier(en.Name, en.Id, "Enum", diagnostics);
            foreach (var member in en.Members)
            {
                CheckIdentifier(member.Name, member.Id, "EnumMember", diagnostics);
            }
        }

        foreach (var cls in package.Classes)
        {
            CheckIdentifier(cls.Name, cls.Id, "Class", diagnostics);

            foreach (var group in cls.ComponentGroups)
            {
                CheckIdentifier(group.Name, group.Id, "ComponentGroup", diagnostics);
            }

            foreach (var attr in cls.Attributes)
            {
                CheckIdentifier(attr.Name, attr.Id, "Attribute", diagnostics);
            }

            if (cls.IsAbstract && (cls.References.Count > 0 || cls.ValueRelations.Count > 0))
            {
                AddUnsupported(
                    diagnostics,
                    $"Abstract class '{cls.Name}' declares references or valueRelations, which is not supported in Phase 2 generation.",
                    cls.Id,
                    "Class",
                    cls.Name);
            }

            if (cls.IsMarker)
            {
                var concreteApplicable = package.GetApplicableClasses(cls.Id).Where(c => !c.IsAbstract).ToList();
                if (concreteApplicable.Count == 0)
                {
                    AddUnsupported(
                        diagnostics,
                        $"Marker class '{cls.Name}' has no applicable concrete classes; unrestricted or empty marker targets are not supported in Phase 2 generation.",
                        cls.Id,
                        "Class",
                        cls.Name);
                }
            }
            else
            {
                // Detect inherited attribute name shadowing across ancestor chain.
                var inheritedAttrNames = new HashSet<string>(StringComparer.Ordinal);
                foreach (var ancestor in package.GetAncestors(cls.Id))
                {
                    foreach (var ancAttr in ancestor.Attributes)
                    {
                        inheritedAttrNames.Add(ancAttr.Name);
                    }
                }

                foreach (var attr in cls.Attributes)
                {
                    if (inheritedAttrNames.Contains(attr.Name))
                    {
                        AddUnsupported(
                            diagnostics,
                            $"Class '{cls.Name}' shadows inherited attribute '{attr.Name}', which is not supported in Phase 2 generation.",
                            attr.Id,
                            "Attribute",
                            attr.Name);
                    }
                }
            }

            foreach (var reference in cls.References)
            {
                CheckIdentifier(reference.Name, reference.Id, "Reference", diagnostics);
                if (reference.ContainmentTagName is not null)
                {
                    CheckIdentifier(reference.ContainmentTagName, reference.Id, "Reference", diagnostics);
                }

                if (reference.LinkAttributes is not null)
                {
                    foreach (var la in reference.LinkAttributes)
                    {
                        CheckIdentifier(la.Name, la.Id, "LinkAttribute", diagnostics);
                    }
                }

                ValidateReferenceSupport(package, cls, reference, classesById, refsById, genModel.Target, diagnostics);
            }

            foreach (var vrel in cls.ValueRelations)
            {
                CheckIdentifier(vrel.Name, vrel.Id, "ValueRelation", diagnostics);
                foreach (var attr in vrel.Attributes)
                {
                    CheckIdentifier(attr.Name, attr.Id, "ValueRelationAttribute", diagnostics);
                }
            }
        }

        return diagnostics;
    }

    private static void ValidateReferenceSupport(
        ModelPackage package,
        ClassDefinition owner,
        ReferenceDefinition reference,
        Dictionary<string, ClassDefinition> classesById,
        Dictionary<string, (ClassDefinition Owner, ReferenceDefinition Reference)> refsById,
        GenerationTarget target,
        List<ValidationDiagnostic> diagnostics)
    {
        if (classesById.TryGetValue(reference.TargetClassId, out var targetClass) && targetClass.IsAbstract)
        {
            var concreteTargets = package.GetSubclasses(targetClass.Id, includeSelf: false).Where(c => !c.IsAbstract).ToList();
            if (concreteTargets.Count == 0)
            {
                AddUnsupported(
                    diagnostics,
                    $"Reference '{owner.Name}.{reference.Name}' targets abstract class '{targetClass.Name}' with no concrete subclasses.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }

        if (reference.IsContainment)
        {
            if (reference.Cardinality != ReferenceCardinality.ZeroOrMany)
            {
                AddUnsupported(
                    diagnostics,
                    $"Containment reference '{owner.Name}.{reference.Name}' with cardinality '{reference.Cardinality}' is not supported; only ZeroOrMany containment is supported in Phase 2.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            if (reference.DeletePolicy != DeletePolicy.Cascade)
            {
                AddUnsupported(
                    diagnostics,
                    $"Containment reference '{owner.Name}.{reference.Name}' with deletePolicy '{reference.DeletePolicy}' is not supported; only Cascade containment is supported in Phase 2.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            if (!string.IsNullOrWhiteSpace(reference.OppositeReferenceId))
            {
                AddUnsupported(
                    diagnostics,
                    $"Containment reference '{owner.Name}.{reference.Name}' with oppositeReferenceId is not supported in Phase 2.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            return;
        }

        if (reference.IsDerivedOpposite)
        {
            if (reference.Cardinality != ReferenceCardinality.ZeroOrMany)
            {
                AddUnsupported(
                    diagnostics,
                    $"Derived opposite reference '{owner.Name}.{reference.Name}' with cardinality '{reference.Cardinality}' is not supported; only ZeroOrMany derived opposites are supported in Phase 2.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            if (reference.DeletePolicy != DeletePolicy.Orphan)
            {
                AddUnsupported(
                    diagnostics,
                    $"Derived opposite reference '{owner.Name}.{reference.Name}' with deletePolicy '{reference.DeletePolicy}' is not supported; only Orphan is supported.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            if (reference.OppositeReferenceId is not null &&
                refsById.TryGetValue(reference.OppositeReferenceId, out var oppInfo) &&
                oppInfo.Reference.IsContainment)
            {
                AddUnsupported(
                    diagnostics,
                    $"Derived opposite reference '{owner.Name}.{reference.Name}' pointing to containment reference '{oppInfo.Reference.Name}' is not supported in Phase 2.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            return;
        }

        // Non-containment, non-derived reference
        if (reference.DeletePolicy != DeletePolicy.Orphan)
        {
            AddUnsupported(
                diagnostics,
                $"Non-containment reference '{owner.Name}.{reference.Name}' with deletePolicy '{reference.DeletePolicy}' is not supported; only Orphan is supported in Phase 2.",
                reference.Id,
                "Reference",
                reference.Name);
        }

        if (reference.Cardinality == ReferenceCardinality.OneOrMany)
        {
            AddUnsupported(
                diagnostics,
                $"Reference '{owner.Name}.{reference.Name}' with cardinality 'OneOrMany' is not supported in Phase 2.",
                reference.Id,
                "Reference",
                reference.Name);
        }

        if (reference.OppositeReferenceId is not null && refsById.TryGetValue(reference.OppositeReferenceId, out var opposite))
        {
            if (!opposite.Reference.IsDerivedOpposite || opposite.Reference.Cardinality != ReferenceCardinality.ZeroOrMany)
            {
                AddUnsupported(
                    diagnostics,
                    $"Reference '{owner.Name}.{reference.Name}' opposite '{opposite.Reference.Name}' is not supported; only derived ZeroOrMany opposites (OppositeConflictPolicy.NotApplicable) are supported in Phase 2.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }

        if (reference.Cardinality is ReferenceCardinality.One or ReferenceCardinality.ZeroOrOne)
        {
            if (reference.ReassignPolicy == ReassignPolicy.Reject)
            {
                AddUnsupported(
                    diagnostics,
                    $"Reference '{owner.Name}.{reference.Name}' with reassignPolicy 'Reject' is not supported in Phase 2; only Replace (or default) is supported.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }
        else if (reference.Cardinality == ReferenceCardinality.ZeroOrMany)
        {
            if (reference.DuplicateTargetPolicy is DuplicateTargetPolicy.Ignore or DuplicateTargetPolicy.Replace)
            {
                AddUnsupported(
                    diagnostics,
                    $"Reference '{owner.Name}.{reference.Name}' with duplicateTargetPolicy '{reference.DuplicateTargetPolicy}' is not supported in Phase 2; only RejectIfLinkAttributesDiffer is supported.",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }

            if (target == GenerationTarget.FrifloEcs && (!reference.IsUnique || reference.IsOrdered))
            {
                AddUnsupported(
                    diagnostics,
                    $"Reference '{owner.Name}.{reference.Name}' requires IsUnique={reference.IsUnique}, IsOrdered={reference.IsOrdered}, which is not supported by Friflo ILinkRelation (always unique and unordered).",
                    reference.Id,
                    "Reference",
                    reference.Name);
            }
        }
    }

    private static void CheckIdentifier(
        string name,
        string elementId,
        string elementKind,
        List<ValidationDiagnostic> diagnostics)
    {
        if (!CSharpIdentifierRules.IsValidIdentifier(name))
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                GenerationValidationCodes.InvalidCSharpIdentifier,
                $"{elementKind} name '{name}' is not a valid C# identifier.",
                elementId,
                elementKind,
                name));
        }
    }

    private static void AddUnsupported(
        List<ValidationDiagnostic> diagnostics,
        string message,
        string elementId,
        string elementKind,
        string elementName)
    {
        diagnostics.Add(new ValidationDiagnostic(
            ValidationSeverity.Error,
            GenerationValidationCodes.UnsupportedFeature,
            message,
            elementId,
            elementKind,
            elementName));
    }
}
