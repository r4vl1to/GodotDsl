namespace Modeling.Core.Validation;

public sealed record ValidationDiagnostic(
    ValidationSeverity Severity,
    string Code,
    string Message,
    string ElementId,
    string ElementKind,
    string? ElementName = null);
