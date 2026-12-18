using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Edit.Diagram;
using Modeling.Edit.Layout;

namespace Modeling.Edit;

/// <summary>
/// Single entry point for model and diagram-layout session state and edits.
/// Keeping all state transitions in this service allows adding Undo/Redo (ICommand)
/// later without rewriting the Godot UI layer.
/// </summary>
public sealed class ModelEditingService
{
    public ModelDocument? Document { get; private set; }

    public DiagramLayout? Layout { get; private set; }

    public string? ModelPath { get; private set; }

    public string? LayoutPath { get; private set; }

    public bool IsLoaded => Document is not null && Layout is not null;

    public bool IsDirty { get; private set; }

    public event Action? Changed;

    public void LoadFromFile(string modelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);

        string fullModelPath = Path.GetFullPath(modelPath);
        string layoutPath = LayoutSerializer.GetDefaultLayoutPath(fullModelPath);

        var document = ModelSerializer.LoadFromFile(fullModelPath);
        DiagramLayout? existingLayout = File.Exists(layoutPath)
            ? LayoutSerializer.LoadFromFile(layoutPath)
            : null;

        LoadDocument(document, existingLayout, fullModelPath, layoutPath);
    }

    public void LoadDocument(
        ModelDocument document,
        DiagramLayout? existingLayout = null,
        string? modelPath = null,
        string? layoutPath = null)
    {
        ArgumentNullException.ThrowIfNull(document);

        Document = document;
        Layout = AutoLayoutCalculator.EnsurePositions(document.Package ?? new ModelPackage(), existingLayout);
        ModelPath = modelPath;
        LayoutPath = layoutPath ?? (string.IsNullOrWhiteSpace(modelPath)
            ? null
            : LayoutSerializer.GetDefaultLayoutPath(modelPath));
        IsDirty = false;

        NotifyChanged();
    }

    public void RecomputeAutoLayout()
    {
        EnsureLoaded();
        Layout = AutoLayoutCalculator.ComputeLayout(Document!.Package ?? new ModelPackage());
        NotifyChanged();
    }

    public DiagramSnapshot BuildDiagramProjection()
    {
        EnsureLoaded();
        return DiagramProjection.Build(Document!, Layout!);
    }

    private void EnsureLoaded()
    {
        if (!IsLoaded)
        {
            throw new InvalidOperationException("No model document is currently loaded.");
        }
    }

    private void NotifyChanged()
    {
        Changed?.Invoke();
    }
}
