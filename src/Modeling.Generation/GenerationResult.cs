using Modeling.Core.Validation;
using Modeling.Generation.Ir;
using Modeling.Generation.Output;

namespace Modeling.Generation;

public sealed record GenerationResult(
    bool Succeeded,
    IReadOnlyList<ValidationDiagnostic> Diagnostics,
    IrModel? IrModel,
    IReadOnlyList<GeneratedFile> Files,
    ManifestWriteReport? WriteReport)
{
    public IEnumerable<ValidationDiagnostic> Errors =>
        Diagnostics.Where(d => d.Severity == ValidationSeverity.Error);

    public IEnumerable<ValidationDiagnostic> Warnings =>
        Diagnostics.Where(d => d.Severity == ValidationSeverity.Warning);
}
