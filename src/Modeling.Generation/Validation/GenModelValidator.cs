using Modeling.Core.Validation;
using Modeling.Generation.Config;

namespace Modeling.Generation.Validation;

internal static class CSharpIdentifierRules
{
    public static bool IsValidIdentifier(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        if (!(char.IsLetter(value[0]) || value[0] == '_'))
        {
            return false;
        }

        for (int i = 1; i < value.Length; i++)
        {
            if (!(char.IsLetterOrDigit(value[i]) || value[i] == '_'))
            {
                return false;
            }
        }

        return true;
    }

    public static bool IsValidNamespace(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return false;
        }

        var parts = value.Split('.');
        foreach (var part in parts)
        {
            if (!IsValidIdentifier(part))
            {
                return false;
            }
        }

        return true;
    }
}

public static class GenModelValidator
{
    public static IReadOnlyList<ValidationDiagnostic> Validate(GenModelDocument genModel)
    {
        ArgumentNullException.ThrowIfNull(genModel);
        var diagnostics = new List<ValidationDiagnostic>();

        if (genModel.SchemaVersion != GenModelDocument.CurrentSchemaVersion)
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                GenerationValidationCodes.GenModelSchemaVersionUnsupported,
                $"Unsupported genmodel schemaVersion '{genModel.SchemaVersion}'. Expected {GenModelDocument.CurrentSchemaVersion}.",
                "<genmodel>",
                "GenModel"));
        }

        if (!CSharpIdentifierRules.IsValidNamespace(genModel.RootNamespace))
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                GenerationValidationCodes.GenModelRootNamespaceInvalid,
                $"Invalid rootNamespace '{genModel.RootNamespace}'. Must be a valid dot-separated C# namespace.",
                "<genmodel>",
                "GenModel"));
        }

        if (string.IsNullOrWhiteSpace(genModel.OutputDirectory))
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                GenerationValidationCodes.GenModelOutputDirectoryInvalid,
                "GenModel outputDirectory must be non-empty.",
                "<genmodel>",
                "GenModel"));
        }

        if (genModel.FactoryName is not null && !CSharpIdentifierRules.IsValidIdentifier(genModel.FactoryName))
        {
            diagnostics.Add(new ValidationDiagnostic(
                ValidationSeverity.Error,
                GenerationValidationCodes.GenModelFactoryNameInvalid,
                $"Invalid factoryName '{genModel.FactoryName}'. Must be a valid C# identifier.",
                "<genmodel>",
                "GenModel"));
        }

        return diagnostics;
    }
}
