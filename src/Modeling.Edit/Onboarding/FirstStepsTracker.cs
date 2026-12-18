namespace Modeling.Edit.Onboarding;

public sealed record FirstStepsItem(
    int StepNumber,
    string Title,
    string Hint,
    bool IsCompleted,
    bool IsCurrent);

public sealed record FirstStepsState(
    IReadOnlyList<FirstStepsItem> Steps,
    bool AllCompleted,
    string SummaryText);

public static class FirstStepsTracker
{
    public static FirstStepsState Evaluate(ModelEditingService service)
    {
        ArgumentNullException.ThrowIfNull(service);

        bool hasClass = false;
        bool hasAttribute = false;
        bool hasReference = false;
        bool hasSaved = service.IsLoaded && !service.IsDirty && !string.IsNullOrWhiteSpace(service.ModelPath);

        if (service.IsLoaded && service.Document?.Package is { } package)
        {
            hasClass = package.Classes.Count > 0;
            hasAttribute = package.Classes.Any(c => c.Attributes.Count > 0);
            hasReference = package.Classes.Any(c => c.References.Count > 0);
        }

        var rawSteps = new (int Number, string Title, string Hint, bool Done)[]
        {
            (1, "Crea una clase", "Pulsa «+ Nueva clase» en la barra superior.", hasClass),
            (2, "Añade un dato", "Haz clic en una caja del diagrama y pulsa «+ Atributo» a la derecha.", hasAttribute),
            (3, "Añade un enlace", "Selecciona una caja y pulsa «+ Referencia» a la derecha.", hasReference),
            (4, "Guarda el modelo", "Pulsa «Guardar» arriba para guardar tus cambios y las posiciones.", hasSaved)
        };

        bool assignedCurrent = false;
        var items = new List<FirstStepsItem>(rawSteps.Length);
        string currentHint = string.Empty;

        foreach (var step in rawSteps)
        {
            bool isCurrent = !step.Done && !assignedCurrent;
            if (isCurrent)
            {
                assignedCurrent = true;
                currentHint = $"Siguiente paso ({step.Number}/4): {step.Title} — {step.Hint}";
            }

            items.Add(new FirstStepsItem(step.Number, step.Title, step.Hint, step.Done, isCurrent));
        }

        bool allCompleted = !assignedCurrent;
        string summary = allCompleted
            ? "¡Listo! Ya sabes crear clases, datos, enlaces y guardar. Pulsa «Generar» arriba cuando quieras crear el código."
            : currentHint;

        return new FirstStepsState(items, allCompleted, summary);
    }
}
