using Modeling.Core.Model;
using Modeling.Core.Validation;
using Modeling.Generation.Config;
using Modeling.Generation.Emitters;
using Modeling.Generation.Ir;
using Modeling.Generation.Output;
using Modeling.Generation.Profiles;
using Modeling.Generation.Validation;

namespace Modeling.Generation;

public sealed class ModelGenerationPipeline
{
    private readonly ModelValidator _coreValidator = new();
    private readonly Dictionary<GenerationTarget, ICodeGenerator> _generators = new();
    private readonly List<IProfileValidator> _profileValidators = [];

    public ModelGenerationPipeline()
        : this([new FrifloEcsCodeGenerator(), new OopCodeGenerator()], [new FrifloProfileValidator()])
    {
    }

    public ModelGenerationPipeline(
        IEnumerable<ICodeGenerator> generators,
        IEnumerable<IProfileValidator>? profileValidators = null)
    {
        ArgumentNullException.ThrowIfNull(generators);
        foreach (var generator in generators)
        {
            _generators[generator.Target] = generator;
        }

        if (profileValidators is not null)
        {
            _profileValidators.AddRange(profileValidators);
        }
    }

    public void RegisterGenerator(ICodeGenerator generator)
    {
        ArgumentNullException.ThrowIfNull(generator);
        _generators[generator.Target] = generator;
    }

    public void RegisterProfileValidator(IProfileValidator validator)
    {
        ArgumentNullException.ThrowIfNull(validator);
        _profileValidators.Add(validator);
    }

    public IReadOnlyList<ValidationDiagnostic> ValidateOnly(ModelDocument document, GenModelDocument genModel)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(genModel);

        var diagnostics = new List<ValidationDiagnostic>();

        diagnostics.AddRange(GenModelValidator.Validate(genModel));

        var coreResult = _coreValidator.Validate(document);
        diagnostics.AddRange(coreResult.Diagnostics);

        if (!_generators.ContainsKey(genModel.Target))
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                GenerationValidationCodes.UnsupportedTarget,
                $"No code generator is registered for target '{genModel.Target}'.",
                "<genmodel>",
                "GenModel"));
        }

        // Only run profile & subset checks when core model structure is valid (so cross-references exist).
        if (coreResult.IsValid)
        {
            foreach (var profileValidator in _profileValidators)
            {
                if (profileValidator.Target == genModel.Target)
                {
                    diagnostics.AddRange(profileValidator.Validate(document, genModel));
                }
            }

            diagnostics.AddRange(SupportedSubsetValidator.Validate(document, genModel));
        }

        return diagnostics;
    }

    public GenerationResult GenerateInMemory(ModelDocument document, GenModelDocument genModel)
    {
        var diagnostics = ValidateOnly(document, genModel);
        if (diagnostics.Any(d => d.Severity == ValidationSeverity.Error))
        {
            return new GenerationResult(false, diagnostics, null, [], null);
        }

        var ir = IrBuilder.Build(document, genModel);
        var generator = _generators[genModel.Target];
        var files = generator.Generate(ir, genModel);
        return new GenerationResult(true, diagnostics, ir, files, null);
    }

    public GenerationResult GenerateToDirectory(
        ModelDocument document,
        GenModelDocument genModel,
        string? baseDirectory = null)
    {
        var inMemory = GenerateInMemory(document, genModel);
        if (!inMemory.Succeeded)
        {
            // Never write or delete anything when validation fails.
            return inMemory;
        }

        string resolvedOutputDir = Path.IsPathRooted(genModel.OutputDirectory) || string.IsNullOrEmpty(baseDirectory)
            ? genModel.OutputDirectory
            : Path.Combine(baseDirectory, genModel.OutputDirectory);

        var report = ManifestFileWriter.Write(resolvedOutputDir, genModel.Target, inMemory.Files);
        return inMemory with { WriteReport = report };
    }
}
