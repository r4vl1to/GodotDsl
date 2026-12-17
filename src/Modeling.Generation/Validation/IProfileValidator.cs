using Modeling.Core.Model;
using Modeling.Core.Validation;
using Modeling.Generation.Config;

namespace Modeling.Generation.Validation;

/// <summary>
/// Extension point for architecture-specific profile validation rules (e.g., Friflo 256-slot limit,
/// O(N) relation hints). Plugged into <see cref="ModelGenerationPipeline"/> before code emission.
/// </summary>
public interface IProfileValidator
{
    GenerationTarget Target { get; }

    IReadOnlyList<ValidationDiagnostic> Validate(ModelDocument document, GenModelDocument genModel);
}
