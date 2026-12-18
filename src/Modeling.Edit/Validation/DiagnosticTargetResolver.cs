using Modeling.Core.Model;
using Modeling.Core.Validation;

namespace Modeling.Edit.Validation;

public sealed record DiagnosticNavigationTarget(
    ValidationDiagnostic Diagnostic,
    string? ClassId,
    string? MemberId,
    string DisplayLocation);

public static class DiagnosticTargetResolver
{
    public static DiagnosticNavigationTarget Resolve(ModelDocument document, ValidationDiagnostic diagnostic)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(diagnostic);

        var package = document.Package;
        string id = diagnostic.ElementId;

        if (package is not null && !string.IsNullOrWhiteSpace(id))
        {
            foreach (var cls in package.Classes)
            {
                if (string.Equals(cls.Id, id, StringComparison.Ordinal))
                {
                    return new DiagnosticNavigationTarget(
                        diagnostic,
                        cls.Id,
                        MemberId: null,
                        DisplayLocation: $"Clase '{cls.Name}'");
                }

                foreach (var attr in cls.Attributes)
                {
                    if (string.Equals(attr.Id, id, StringComparison.Ordinal))
                    {
                        return new DiagnosticNavigationTarget(
                            diagnostic,
                            cls.Id,
                            MemberId: attr.Id,
                            DisplayLocation: $"Dato '{cls.Name}.{attr.Name}'");
                    }
                }

                foreach (var reference in cls.References)
                {
                    if (string.Equals(reference.Id, id, StringComparison.Ordinal))
                    {
                        return new DiagnosticNavigationTarget(
                            diagnostic,
                            cls.Id,
                            MemberId: reference.Id,
                            DisplayLocation: $"Enlace '{cls.Name}.{reference.Name}'");
                    }

                    if (reference.LinkAttributes is not null)
                    {
                        foreach (var lattr in reference.LinkAttributes)
                        {
                            if (string.Equals(lattr.Id, id, StringComparison.Ordinal))
                            {
                                return new DiagnosticNavigationTarget(
                                    diagnostic,
                                    cls.Id,
                                    MemberId: reference.Id,
                                    DisplayLocation: $"Enlace '{cls.Name}.{reference.Name}' ({lattr.Name})");
                            }
                        }
                    }
                }

                foreach (var group in cls.ComponentGroups)
                {
                    if (string.Equals(group.Id, id, StringComparison.Ordinal))
                    {
                        return new DiagnosticNavigationTarget(
                            diagnostic,
                            cls.Id,
                            MemberId: null,
                            DisplayLocation: $"Clase '{cls.Name}' ({group.Name})");
                    }
                }

                foreach (var vrel in cls.ValueRelations)
                {
                    if (string.Equals(vrel.Id, id, StringComparison.Ordinal) ||
                        vrel.Attributes.Any(a => string.Equals(a.Id, id, StringComparison.Ordinal)))
                    {
                        return new DiagnosticNavigationTarget(
                            diagnostic,
                            cls.Id,
                            MemberId: null,
                            DisplayLocation: $"Clase '{cls.Name}' ({vrel.Name})");
                    }
                }
            }

            foreach (var en in package.Enums)
            {
                if (string.Equals(en.Id, id, StringComparison.Ordinal) ||
                    en.Members.Any(m => string.Equals(m.Id, id, StringComparison.Ordinal)))
                {
                    return new DiagnosticNavigationTarget(
                        diagnostic,
                        ClassId: null,
                        MemberId: null,
                        DisplayLocation: $"Lista de opciones '{en.Name}'");
                }
            }

            foreach (var dt in package.DataTypes)
            {
                if (string.Equals(dt.Id, id, StringComparison.Ordinal))
                {
                    return new DiagnosticNavigationTarget(
                        diagnostic,
                        ClassId: null,
                        MemberId: null,
                        DisplayLocation: $"Tipo '{dt.Name}'");
                }
            }
        }

        string fallback = string.IsNullOrWhiteSpace(diagnostic.ElementName)
            ? diagnostic.ElementKind
            : $"{diagnostic.ElementKind} '{diagnostic.ElementName}'";

        return new DiagnosticNavigationTarget(diagnostic, ClassId: null, MemberId: null, DisplayLocation: fallback);
    }
}
