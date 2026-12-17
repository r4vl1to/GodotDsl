namespace Modeling.Core.Validation;

public sealed class ValidationResult
{
    public IReadOnlyList<ValidationDiagnostic> Diagnostics { get; }

    public IReadOnlyList<ValidationDiagnostic> Errors { get; }

    public IReadOnlyList<ValidationDiagnostic> Warnings { get; }

    public bool IsValid => Errors.Count == 0;

    public ValidationResult(IEnumerable<ValidationDiagnostic> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(diagnostics);
        Diagnostics = diagnostics.ToList();
        Errors = Diagnostics.Where(d => d.Severity == ValidationSeverity.Error).ToList();
        Warnings = Diagnostics.Where(d => d.Severity == ValidationSeverity.Warning).ToList();
    }
}
