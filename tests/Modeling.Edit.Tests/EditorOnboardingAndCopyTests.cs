using Modeling.Core.Validation;
using Modeling.Edit.Diagram;
using Modeling.Edit.Help;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class EditorOnboardingAndCopyTests
{
    [Fact]
    public void CreateNew_AddClassAttributeReference_SaveAndReload_ProducesValidModel()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_newmodel_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);

            var service = new ModelEditingService();
            service.CreateNew("MiJuego");

            Assert.True(service.IsLoaded);
            Assert.True(service.IsDirty);
            Assert.Null(service.ModelPath);

            // Create two classes, add an attribute and a reference with zero JSON editing.
            var heroId = service.AddClass("Heroe").ElementId!;
            var itemId = service.AddClass("Objeto").ElementId!;

            // Before adding data/links, DiagramProjection displays friendly empty hints on the class box.
            var emptySnapshot = service.BuildDiagramProjection();
            var heroNodeEmpty = emptySnapshot.Nodes.Single(n => n.ClassId == heroId);
            Assert.Contains(heroNodeEmpty.Rows, r => r.Kind == DiagramRowKind.EmptyHint && r.Label.Contains("+ Atributo"));
            Assert.Contains(heroNodeEmpty.Rows, r => r.Kind == DiagramRowKind.EmptyHint && r.Label.Contains("+ Referencia"));

            service.AddAttribute(heroId, "Nombre", "dt_string");
            service.AddReference(heroId, "Arma", itemId);

            // After adding attribute + reference, empty hints disappear on Heroe.
            var filledSnapshot = service.BuildDiagramProjection();
            var heroNodeFilled = filledSnapshot.Nodes.Single(n => n.ClassId == heroId);
            Assert.DoesNotContain(heroNodeFilled.Rows, r => r.Kind == DiagramRowKind.EmptyHint);

            // SaveAs without extension automatically appends .model.json and writes sibling .layout.json.
            string chosenPath = Path.Combine(tempDir, "mi_juego");
            var saveResult = service.SaveAs(chosenPath);

            Assert.EndsWith("mi_juego.model.json", saveResult.ModelPath);
            Assert.EndsWith("mi_juego.layout.json", saveResult.LayoutPath);
            Assert.True(File.Exists(saveResult.ModelPath));
            Assert.True(File.Exists(saveResult.LayoutPath));
            Assert.False(service.IsDirty);

            var validation = new ModelValidator().Validate(service.Document!);
            Assert.True(validation.IsValid, string.Join("\n", validation.Errors.Select(e => e.Message)));

            // Reopen from disk and confirm everything persisted intact.
            var reopened = new ModelEditingService();
            reopened.LoadFromFile(saveResult.ModelPath);
            Assert.Equal(2, reopened.Document!.Package.Classes.Count);
            Assert.Single(reopened.GetClass(heroId)!.Attributes);
            Assert.Single(reopened.GetClass(heroId)!.References);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void HelpGuide_CoversAllRequiredConcepts_WithoutTechnicalJargon()
    {
        string guide = EditorCopy.HelpGuideText;

        // Required concepts in plain Spanish
        Assert.Contains("Clase", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Dato", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Enlace", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Herencia", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Contención", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Marcadora", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Guardar", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("*", guide, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("ejemplo", guide, StringComparison.OrdinalIgnoreCase);

        // Forbidden technical terms in end-user help text
        string[] forbiddenTerms =
        [
            "ECS",
            "serializationKey",
            "ComponentGroup",
            "Friflo",
            "GraphEdit",
            "JSON",
            "M1",
            "M2",
            "M0"
        ];

        foreach (var term in forbiddenTerms)
        {
            Assert.DoesNotContain(term, guide, StringComparison.OrdinalIgnoreCase);
        }

        // Check standalone "IR" token (avoid matching words like "ir" or "servir")
        Assert.DoesNotContain(" IR ", guide, StringComparison.Ordinal);
        Assert.DoesNotContain("(IR)", guide, StringComparison.Ordinal);
    }

    [Fact]
    public void PlainSpanishWarnings_ExplainWhatHappensAndWhatToDo_WithoutInternalFilePaths()
    {
        string renameWarn = EditorCopy.BuildRenameWarning("el dato", "Gold", "Coins");
        string deleteWarn = EditorCopy.BuildDeleteWarning("la clase", "Item");

        Assert.Contains("al generar", renameWarn, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("al generar", deleteWarn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Manual/", renameWarn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Manual/", deleteWarn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".cs", renameWarn, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(".json", deleteWarn, StringComparison.OrdinalIgnoreCase);
    }
}
