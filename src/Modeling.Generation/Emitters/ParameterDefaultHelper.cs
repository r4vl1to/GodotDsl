using Modeling.Core.Model;
using Modeling.Generation.Ir;

namespace Modeling.Generation.Emitters;

internal static class ParameterDefaultHelper
{
    /// <summary>
    /// Formats Create&lt;Class&gt; parameters preserving exact declaration order (ancestors -> own attributes ->
    /// required One references). Emits C# optional parameter defaults only for the trailing contiguous suffix
    /// of parameters whose default is a valid C# compile-time constant (or null for nullable attributes without
    /// a default), preventing CS1737/CS1736 and never reordering positional parameters.
    /// </summary>
    public static void AppendCreateParameters(
        List<string> parameters,
        IReadOnlyList<IrAttribute> effectiveAttributes,
        IReadOnlyList<IrReference> requiredOneRefs,
        Func<IrReference, string> formatOneRefParameter)
    {
        int attrCount = effectiveAttributes.Count;
        var optionalDefaults = new string?[attrCount];

        // Only if there are no required One references at the end can trailing attributes be optional.
        if (requiredOneRefs.Count == 0)
        {
            for (int i = attrCount - 1; i >= 0; i--)
            {
                string? defaultExpr = GetCompileTimeParameterDefault(effectiveAttributes[i]);
                if (defaultExpr is null)
                {
                    break;
                }

                optionalDefaults[i] = defaultExpr;
            }
        }

        for (int i = 0; i < attrCount; i++)
        {
            var attr = effectiveAttributes[i];
            if (optionalDefaults[i] is { } def)
            {
                parameters.Add($"{attr.Type.CSharpTypeName} {attr.ParameterName} = {def}");
            }
            else
            {
                parameters.Add($"{attr.Type.CSharpTypeName} {attr.ParameterName}");
            }
        }

        foreach (var oneRef in requiredOneRefs)
        {
            parameters.Add(formatOneRefParameter(oneRef));
        }
    }

    public static string? GetCompileTimeParameterDefault(IrAttribute attr)
    {
        if (attr.DefaultValueCSharpExpression is not null)
        {
            // Guid.Parse("...") is not a C# compile-time constant expression (CS1736).
            if (attr.Type.PrimitiveKind == PrimitiveKind.Guid)
            {
                return null;
            }

            return attr.DefaultValueCSharpExpression;
        }

        return attr.Type.IsNullable ? "null" : null;
    }
}
