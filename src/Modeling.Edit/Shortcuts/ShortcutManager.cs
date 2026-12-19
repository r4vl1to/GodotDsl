namespace Modeling.Edit.Shortcuts;

/// <summary>
/// Manages configurable keyboard shortcuts, conflict detection/resolution, defaults,
/// and preference serialization without any Godot dependency.
/// </summary>
public sealed class ShortcutManager
{
    private static readonly KeyBinding AlternateRedoBinding = new("Z", ctrl: true, shift: true);

    private static readonly IReadOnlyList<EditorActionDescriptor> ActionDescriptors =
    [
        new(EditorActionId.DeleteSelected, "Borrar elemento seleccionado", "Borra la clase, dato o enlace seleccionado.", new KeyBinding("Delete")),
        new(EditorActionId.Undo, "Deshacer", "Revierte el último cambio realizado.", new KeyBinding("Z", ctrl: true)),
        new(EditorActionId.Redo, "Rehacer", "Vuelve a aplicar el último cambio deshecho.", new KeyBinding("Y", ctrl: true)),
        new(EditorActionId.Save, "Guardar modelo", "Guarda el modelo y la posición de las cajas.", new KeyBinding("S", ctrl: true)),
        new(EditorActionId.NewModel, "Nuevo modelo", "Crea un modelo en blanco.", new KeyBinding("N", ctrl: true)),
        new(EditorActionId.OpenModel, "Abrir modelo", "Abre un archivo de modelo existente.", new KeyBinding("O", ctrl: true)),
        new(EditorActionId.AddClass, "Nueva clase", "Añade una clase nueva al diagrama.", new KeyBinding("N", ctrl: true, shift: true)),
        new(EditorActionId.Validate, "Validar modelo", "Comprueba errores y avisos en el modelo.", new KeyBinding("V", ctrl: true, shift: true)),
        new(EditorActionId.Generate, "Generar código", "Valida y genera el código en la carpeta configurada.", new KeyBinding("G", ctrl: true)),
        new(EditorActionId.AutoLayout, "Reorganizar diagrama", "Coloca todas las cajas automáticamente sin solapamientos.", new KeyBinding("L", ctrl: true)),
        new(EditorActionId.OpenHelp, "Abrir guía rápida (?)", "Abre la ayuda integrada en español sencillo.", new KeyBinding("F1")),
        new(EditorActionId.OpenShortcuts, "Abrir atajos de teclado", "Abre el panel para consultar o cambiar los atajos.", new KeyBinding("K", ctrl: true))
    ];

    private static readonly Dictionary<EditorActionId, EditorActionDescriptor> DescriptorsById =
        ActionDescriptors.ToDictionary(d => d.Id);

    private readonly Dictionary<EditorActionId, KeyBinding?> _bindings = new();

    public ShortcutManager()
    {
        ResetToDefaults();
    }

    public IReadOnlyList<EditorActionDescriptor> Descriptors => ActionDescriptors;

    public static EditorActionDescriptor GetDescriptor(EditorActionId action) => DescriptorsById[action];

    public KeyBinding? GetBinding(EditorActionId action) =>
        _bindings.TryGetValue(action, out var binding) ? binding : null;

    public string GetDisplayText(EditorActionId action)
    {
        var binding = GetBinding(action);
        return binding is null ? "(Sin atajo)" : binding.ToDisplayString();
    }

    public ShortcutConflict? FindConflict(EditorActionId targetAction, KeyBinding candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);

        foreach (var descriptor in ActionDescriptors)
        {
            if (descriptor.Id == targetAction)
            {
                continue;
            }

            if (_bindings.TryGetValue(descriptor.Id, out var existing) &&
                existing is not null &&
                existing.Equals(candidate))
            {
                return new ShortcutConflict(descriptor.Id, descriptor.Label, existing);
            }
        }

        return null;
    }

    public ShortcutAssignmentResult Assign(
        EditorActionId targetAction,
        KeyBinding newBinding,
        ShortcutConflictStrategy conflictStrategy = ShortcutConflictStrategy.RejectIfConflict)
    {
        ArgumentNullException.ThrowIfNull(newBinding);

        if (!newBinding.IsAssignable)
        {
            return new ShortcutAssignmentResult(
                Applied: false,
                ErrorMessage: "Esa tecla no se puede usar como atajo (usa otra tecla o combinación).");
        }

        var conflict = FindConflict(targetAction, newBinding);
        if (conflict is not null)
        {
            switch (conflictStrategy)
            {
                case ShortcutConflictStrategy.RejectIfConflict:
                    return new ShortcutAssignmentResult(
                        Applied: false,
                        Conflict: conflict,
                        ErrorMessage: $"La combinación '{newBinding.ToDisplayString()}' ya está en uso por '{conflict.ConflictingActionLabel}'.");

                case ShortcutConflictStrategy.SwapWithConflicting:
                    var previousTargetBinding = GetBinding(targetAction);
                    _bindings[conflict.ConflictingAction] = previousTargetBinding;
                    _bindings[targetAction] = newBinding;
                    return new ShortcutAssignmentResult(Applied: true);

                case ShortcutConflictStrategy.ReplaceAndClearConflicting:
                    _bindings[conflict.ConflictingAction] = null;
                    _bindings[targetAction] = newBinding;
                    return new ShortcutAssignmentResult(Applied: true);
            }
        }

        _bindings[targetAction] = newBinding;
        return new ShortcutAssignmentResult(Applied: true);
    }

    public void ClearBinding(EditorActionId action)
    {
        _bindings[action] = null;
    }

    public bool IsDefault(EditorActionId action)
    {
        var current = GetBinding(action);
        return current is not null && current.Equals(DescriptorsById[action].DefaultBinding);
    }

    public ShortcutAssignmentResult ResetActionToDefault(
        EditorActionId action,
        ShortcutConflictStrategy conflictStrategy = ShortcutConflictStrategy.RejectIfConflict)
    {
        return Assign(action, DescriptorsById[action].DefaultBinding, conflictStrategy);
    }

    public void ResetToDefaults()
    {
        _bindings.Clear();
        foreach (var descriptor in ActionDescriptors)
        {
            _bindings[descriptor.Id] = descriptor.DefaultBinding;
        }
    }

    public bool TryResolveAction(KeyBinding pressed, out EditorActionId action)
    {
        ArgumentNullException.ThrowIfNull(pressed);

        foreach (var descriptor in ActionDescriptors)
        {
            if (_bindings.TryGetValue(descriptor.Id, out var bound) &&
                bound is not null &&
                bound.Equals(pressed))
            {
                action = descriptor.Id;
                return true;
            }
        }

        // Standard secondary Redo shortcut (Ctrl+Shift+Z) works automatically whenever unused
        // and Redo still uses its default Ctrl+Y binding.
        if (pressed.Equals(AlternateRedoBinding) &&
            GetBinding(EditorActionId.Redo)?.Equals(DescriptorsById[EditorActionId.Redo].DefaultBinding) == true)
        {
            action = EditorActionId.Redo;
            return true;
        }

        action = default;
        return false;
    }

    public Dictionary<string, string?> ExportToPreferences()
    {
        var result = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var descriptor in ActionDescriptors)
        {
            var binding = GetBinding(descriptor.Id);
            result[descriptor.Id.ToString()] = binding?.ToStorageString() ?? string.Empty;
        }

        return result;
    }

    public void LoadFromPreferences(Dictionary<string, string?>? saved)
    {
        ResetToDefaults();
        if (saved is null || saved.Count == 0)
        {
            return;
        }

        // First apply explicit overrides cleanly while preventing duplicate bindings from hand-edited prefs.
        var desired = new Dictionary<EditorActionId, KeyBinding?>();
        foreach (var descriptor in ActionDescriptors)
        {
            desired[descriptor.Id] = descriptor.DefaultBinding;
        }

        foreach (var (key, rawValue) in saved)
        {
            if (!Enum.TryParse<EditorActionId>(key, ignoreCase: false, out var actionId))
            {
                continue;
            }

            if (string.IsNullOrEmpty(rawValue))
            {
                desired[actionId] = null;
            }
            else if (KeyBinding.TryParse(rawValue, out var parsed) && parsed is not null)
            {
                desired[actionId] = parsed;
            }
        }

        // Apply loaded values deduplicating any accidental conflict (saved custom bindings win over defaults).
        var usedBindings = new HashSet<KeyBinding>();
        _bindings.Clear();

        // Pass 1: actions explicitly present in saved preferences take priority.
        foreach (var descriptor in ActionDescriptors)
        {
            if (!saved.ContainsKey(descriptor.Id.ToString()))
            {
                continue;
            }

            var candidate = desired[descriptor.Id];
            if (candidate is not null && usedBindings.Add(candidate))
            {
                _bindings[descriptor.Id] = candidate;
            }
            else
            {
                _bindings[descriptor.Id] = null;
            }
        }

        // Pass 2: actions missing from saved preferences keep defaults if not taken.
        foreach (var descriptor in ActionDescriptors)
        {
            if (_bindings.ContainsKey(descriptor.Id))
            {
                continue;
            }

            var fallback = descriptor.DefaultBinding;
            _bindings[descriptor.Id] = usedBindings.Add(fallback) ? fallback : null;
        }
    }
}
