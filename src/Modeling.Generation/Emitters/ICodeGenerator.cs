using Modeling.Generation.Config;
using Modeling.Generation.Ir;
using Modeling.Generation.Output;

namespace Modeling.Generation.Emitters;

public interface ICodeGenerator
{
    GenerationTarget Target { get; }

    IReadOnlyList<GeneratedFile> Generate(IrModel model, GenModelDocument genModel);
}
