#nullable enable
using System;
using System.Collections.Generic;
using Godot;
using Modeling.Edit.Shortcuts;

namespace Game.Editor;

/// <summary>
/// Thin Godot UI view for the "Atajos de teclado" dialog and conflict resolution dialog.
/// Delegates all shortcut logic, conflict detection, and defaults to ShortcutManager.
/// </summary>
public sealed class ShortcutsDialogView
{
    private const string SwapCustomAction = "swap";

    private static readonly Color MutedColor = new(0.72f, 0.76f, 0.82f);
    private static readonly Color CaptureColor = new(1.00f, 0.76f, 0.30f);
    private static readonly Color FeedbackNormalColor = new(0.68f, 0.90f, 0.74f);
    private static readonly Color FeedbackWarningColor = new(1.00f, 0.80f, 0.36f);

    private readonly AcceptDialog _dialog;
    private readonly VBoxContainer _listContainer;
    private readonly Label _feedbackLabel;
    private readonly CheckBox _confirmDeleteCheckBox;
    private readonly Button _resetDefaultsButton;
    private readonly ConfirmationDialog _conflictDialog;
    private readonly ShortcutManager _shortcuts;
    private readonly Func<bool> _getConfirmBeforeDelete;
    private readonly Action<bool> _setConfirmBeforeDelete;
    private readonly Action _onShortcutsOrOptionsChanged;

    private readonly Dictionary<EditorActionId, Button> _captureButtons = new();
    private readonly Dictionary<EditorActionId, Button> _resetButtons = new();
    private EditorActionId? _capturingAction;
    private (EditorActionId TargetAction, KeyBinding Candidate, ShortcutConflict Conflict)? _pendingConflict;

    public ShortcutsDialogView(
        AcceptDialog dialog,
        VBoxContainer listContainer,
        Label feedbackLabel,
        CheckBox confirmDeleteCheckBox,
        Button resetDefaultsButton,
        ConfirmationDialog conflictDialog,
        ShortcutManager shortcuts,
        Func<bool> getConfirmBeforeDelete,
        Action<bool> setConfirmBeforeDelete,
        Action onShortcutsOrOptionsChanged)
    {
        _dialog = dialog;
        _listContainer = listContainer;
        _feedbackLabel = feedbackLabel;
        _confirmDeleteCheckBox = confirmDeleteCheckBox;
        _resetDefaultsButton = resetDefaultsButton;
        _conflictDialog = conflictDialog;
        _shortcuts = shortcuts;
        _getConfirmBeforeDelete = getConfirmBeforeDelete;
        _setConfirmBeforeDelete = setConfirmBeforeDelete;
        _onShortcutsOrOptionsChanged = onShortcutsOrOptionsChanged;

        _dialog.Unresizable = false;
        _dialog.WrapControls = false;
        _dialog.MinSize = new Vector2I(520, 340);
        _dialog.OkButtonText = "Cerrar";

        _conflictDialog.Unresizable = false;
        _conflictDialog.WrapControls = false;
        _conflictDialog.MinSize = new Vector2I(440, 200);
        _conflictDialog.DialogAutowrap = true;
        _conflictDialog.OkButtonText = "Reasignar aquí";
        _conflictDialog.CancelButtonText = "Cancelar";
        _conflictDialog.AddButton("Intercambiar", right: false, action: SwapCustomAction);

        _dialog.WindowInput += OnDialogWindowInput;
        _dialog.CloseRequested += CancelCapture;
        _dialog.Confirmed += CancelCapture;

        _confirmDeleteCheckBox.Toggled += OnConfirmDeleteToggled;
        _resetDefaultsButton.Pressed += OnResetDefaultsPressed;

        _conflictDialog.Confirmed += OnConflictReplaceConfirmed;
        _conflictDialog.CustomAction += OnConflictCustomAction;
        _conflictDialog.Canceled += OnConflictCanceled;
    }

    public bool IsCapturing => _capturingAction.HasValue;

    public void Open()
    {
        _capturingAction = null;
        _pendingConflict = null;
        _confirmDeleteCheckBox.SetPressedNoSignal(_getConfirmBeforeDelete());
        SetFeedback("Haz clic en un atajo y pulsa la nueva combinación de teclas (Esc para cancelar).", isWarning: false);
        RebuildRows();
        _dialog.PopupCenteredClamped(new Vector2I(680, 520), 0.85f);
    }

    public void CancelCapture()
    {
        if (!_capturingAction.HasValue)
        {
            return;
        }

        _capturingAction = null;
        RefreshRowTexts();
    }

    public static bool TryMapKeyEvent(InputEventKey keyEvent, out KeyBinding? binding)
    {
        binding = null;
        Key key = keyEvent.Keycode != Key.None ? keyEvent.Keycode : keyEvent.PhysicalKeycode;
        if (key == Key.None || IsModifierOnly(key))
        {
            return false;
        }

        string? canonicalKey = MapGodotKeyToCanonicalName(key);
        if (string.IsNullOrEmpty(canonicalKey))
        {
            return false;
        }

        bool ctrl = keyEvent.CtrlPressed || keyEvent.MetaPressed;
        var candidate = new KeyBinding(canonicalKey, ctrl: ctrl, shift: keyEvent.ShiftPressed, alt: keyEvent.AltPressed);
        if (!candidate.IsAssignable)
        {
            return false;
        }

        binding = candidate;
        return true;
    }

    private void OnDialogWindowInput(InputEvent @event)
    {
        if (!_capturingAction.HasValue || _conflictDialog.Visible)
        {
            return;
        }

        if (@event is not InputEventKey keyEvent || !keyEvent.Pressed || keyEvent.Echo)
        {
            return;
        }

        Key key = keyEvent.Keycode != Key.None ? keyEvent.Keycode : keyEvent.PhysicalKeycode;
        if (IsModifierOnly(key))
        {
            return;
        }

        // Consume all non-modifier key presses while capturing so Esc/Space/Enter don't activate dialog buttons.
        _dialog.SetInputAsHandled();

        if (key == Key.Escape)
        {
            CancelCapture();
            SetFeedback("Cambio de atajo cancelado.", isWarning: false);
            return;
        }

        if (!TryMapKeyEvent(keyEvent, out var candidate) || candidate is null)
        {
            SetFeedback("Esa tecla no es compatible como atajo. Prueba otra tecla o combinación.", isWarning: true);
            return;
        }

        ApplyCapturedBinding(_capturingAction.Value, candidate);
    }

    private void ApplyCapturedBinding(EditorActionId action, KeyBinding candidate)
    {
        _capturingAction = null;
        var result = _shortcuts.Assign(action, candidate, ShortcutConflictStrategy.RejectIfConflict);

        if (result.Applied)
        {
            RefreshRowTexts();
            var desc = ShortcutManager.GetDescriptor(action);
            SetFeedback($"Atajo de «{desc.Label}» actualizado a {candidate.ToDisplayString()}.", isWarning: false);
            _onShortcutsOrOptionsChanged();
            return;
        }

        if (result.Conflict is not null)
        {
            RefreshRowTexts();
            _pendingConflict = (action, candidate, result.Conflict);
            var targetDesc = ShortcutManager.GetDescriptor(action);
            var existingBinding = _shortcuts.GetBinding(action);
            string swapHint = existingBinding is null
                ? $"• Intercambiar: «{result.Conflict.ConflictingActionLabel}» quedará sin atajo."
                : $"• Intercambiar: «{result.Conflict.ConflictingActionLabel}» pasará a usar {existingBinding.ToDisplayString()}.";

            _conflictDialog.Title = "Atajo ya en uso";
            _conflictDialog.DialogText =
                $"La combinación {candidate.ToDisplayString()} ya está asignada a «{result.Conflict.ConflictingActionLabel}».\n\n" +
                $"¿Qué quieres hacer al asignarla a «{targetDesc.Label}»?\n" +
                $"{swapHint}\n" +
                $"• Reasignar aquí: «{result.Conflict.ConflictingActionLabel}» quedará sin atajo.";
            _conflictDialog.PopupCenteredClamped(new Vector2I(500, 250), 0.85f);
            return;
        }

        RefreshRowTexts();
        SetFeedback(result.ErrorMessage ?? "No se pudo asignar esa combinación.", isWarning: true);
    }

    private void OnConflictReplaceConfirmed()
    {
        ResolvePendingConflict(ShortcutConflictStrategy.ReplaceAndClearConflicting);
    }

    private void OnConflictCustomAction(StringName action)
    {
        if (string.Equals(action.ToString(), SwapCustomAction, StringComparison.Ordinal))
        {
            _conflictDialog.Hide();
            ResolvePendingConflict(ShortcutConflictStrategy.SwapWithConflicting);
        }
    }

    private void OnConflictCanceled()
    {
        _pendingConflict = null;
        SetFeedback("Se mantuvo la configuración anterior sin cambios.", isWarning: false);
    }

    private void ResolvePendingConflict(ShortcutConflictStrategy strategy)
    {
        if (!_pendingConflict.HasValue)
        {
            return;
        }

        var (targetAction, candidate, conflict) = _pendingConflict.Value;
        _pendingConflict = null;

        var result = _shortcuts.Assign(targetAction, candidate, strategy);
        RefreshRowTexts();

        if (!result.Applied)
        {
            SetFeedback(result.ErrorMessage ?? "No se pudo resolver el conflicto.", isWarning: true);
            return;
        }

        var targetDesc = ShortcutManager.GetDescriptor(targetAction);
        string summary = strategy == ShortcutConflictStrategy.SwapWithConflicting
            ? $"Atajos intercambiados entre «{targetDesc.Label}» y «{conflict.ConflictingActionLabel}»."
            : $"«{targetDesc.Label}» usa ahora {candidate.ToDisplayString()} («{conflict.ConflictingActionLabel}» quedó sin atajo).";

        SetFeedback(summary, isWarning: false);
        _onShortcutsOrOptionsChanged();
    }

    private void OnConfirmDeleteToggled(bool pressed)
    {
        _setConfirmBeforeDelete(pressed);
        SetFeedback(
            pressed
                ? "Confirmación al borrar activada."
                : "Confirmación al borrar desactivada (si borras algo por error, siempre puedes usar Deshacer).",
            isWarning: false);
        _onShortcutsOrOptionsChanged();
    }

    private void OnResetDefaultsPressed()
    {
        _capturingAction = null;
        _pendingConflict = null;
        _shortcuts.ResetToDefaults();
        _setConfirmBeforeDelete(true);
        _confirmDeleteCheckBox.SetPressedNoSignal(true);
        RefreshRowTexts();
        SetFeedback("Se han restaurado todos los atajos y opciones por defecto.", isWarning: false);
        _onShortcutsOrOptionsChanged();
    }

    private void RebuildRows()
    {
        _captureButtons.Clear();
        _resetButtons.Clear();
        var existing = new List<Node>();
        foreach (Node child in _listContainer.GetChildren())
        {
            existing.Add(child);
        }

        foreach (var child in existing)
        {
            _listContainer.RemoveChild(child);
            child.QueueFree();
        }

        foreach (var descriptor in _shortcuts.Descriptors)
        {
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);

            var textCol = new VBoxContainer
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
            };
            textCol.AddThemeConstantOverride("separation", 1);

            var titleLabel = new Label
            {
                Text = descriptor.Label,
                TooltipText = descriptor.Description,
                MouseFilter = Control.MouseFilterEnum.Stop
            };
            var descLabel = new Label
            {
                Text = descriptor.Description,
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            descLabel.AddThemeColorOverride("font_color", MutedColor);
            descLabel.AddThemeFontSizeOverride("font_size", 12);

            textCol.AddChild(titleLabel);
            textCol.AddChild(descLabel);

            var actionId = descriptor.Id;
            var captureBtn = new Button
            {
                CustomMinimumSize = new Vector2(165f, 0f),
                TooltipText = "Haz clic y pulsa la nueva combinación de teclas para esta acción."
            };
            captureBtn.Pressed += () => BeginCapture(actionId);

            var clearBtn = new Button
            {
                Text = "×",
                CustomMinimumSize = new Vector2(28f, 0f),
                TooltipText = "Quitar el atajo de teclado de esta acción."
            };
            clearBtn.Pressed += () => ClearActionBinding(actionId);

            var resetBtn = new Button
            {
                Text = "↺",
                CustomMinimumSize = new Vector2(28f, 0f),
                TooltipText = $"Restaurar el atajo por defecto de esta acción ({descriptor.DefaultBinding.ToDisplayString()})."
            };
            resetBtn.Pressed += () => ResetSingleAction(actionId);

            _captureButtons[actionId] = captureBtn;
            _resetButtons[actionId] = resetBtn;

            row.AddChild(textCol);
            row.AddChild(captureBtn);
            row.AddChild(clearBtn);
            row.AddChild(resetBtn);
            _listContainer.AddChild(row);
        }

        RefreshRowTexts();
    }

    private void BeginCapture(EditorActionId action)
    {
        _capturingAction = action;
        RefreshRowTexts();
        var desc = ShortcutManager.GetDescriptor(action);
        SetFeedback($"Pulsa la nueva combinación para «{desc.Label}» (Esc para cancelar)…", isWarning: true);
    }

    private void ClearActionBinding(EditorActionId action)
    {
        _capturingAction = null;
        _shortcuts.ClearBinding(action);
        RefreshRowTexts();
        var desc = ShortcutManager.GetDescriptor(action);
        SetFeedback($"Se ha quitado el atajo de «{desc.Label}».", isWarning: false);
        _onShortcutsOrOptionsChanged();
    }

    private void ResetSingleAction(EditorActionId action)
    {
        _capturingAction = null;
        var desc = ShortcutManager.GetDescriptor(action);
        var result = _shortcuts.ResetActionToDefault(action, ShortcutConflictStrategy.RejectIfConflict);
        if (result.Applied)
        {
            RefreshRowTexts();
            SetFeedback($"Atajo de «{desc.Label}» restaurado a su valor por defecto ({desc.DefaultBinding.ToDisplayString()}).", isWarning: false);
            _onShortcutsOrOptionsChanged();
            return;
        }

        if (result.Conflict is not null)
        {
            ApplyCapturedBinding(action, desc.DefaultBinding);
            return;
        }

        RefreshRowTexts();
        SetFeedback(result.ErrorMessage ?? "No se pudo restaurar el atajo por defecto.", isWarning: true);
    }

    private void RefreshRowTexts()
    {
        foreach (var (actionId, button) in _captureButtons)
        {
            if (!GodotObject.IsInstanceValid(button))
            {
                continue;
            }

            if (_capturingAction == actionId)
            {
                button.Text = "Pulsa combinación… (Esc)";
                button.AddThemeColorOverride("font_color", CaptureColor);
            }
            else
            {
                button.Text = _shortcuts.GetDisplayText(actionId);
                button.RemoveThemeColorOverride("font_color");
            }
        }

        foreach (var (actionId, resetBtn) in _resetButtons)
        {
            if (GodotObject.IsInstanceValid(resetBtn))
            {
                resetBtn.Disabled = _shortcuts.IsDefault(actionId);
            }
        }
    }

    private void SetFeedback(string message, bool isWarning)
    {
        _feedbackLabel.Text = message;
        _feedbackLabel.AddThemeColorOverride("font_color", isWarning ? FeedbackWarningColor : FeedbackNormalColor);
    }

    private static bool IsModifierOnly(Key key) => key is
        Key.Ctrl or Key.Shift or Key.Alt or Key.Meta;

    private static string? MapGodotKeyToCanonicalName(Key key)
    {
        if (key is >= Key.A and <= Key.Z)
        {
            char c = (char)('A' + ((int)key - (int)Key.A));
            return c.ToString();
        }

        if (key is >= Key.Key0 and <= Key.Key9)
        {
            char c = (char)('0' + ((int)key - (int)Key.Key0));
            return c.ToString();
        }

        if (key is >= Key.F1 and <= Key.F12)
        {
            int num = 1 + ((int)key - (int)Key.F1);
            return $"F{num}";
        }

        return key switch
        {
            Key.Delete => "Delete",
            Key.Backspace => "Backspace",
            Key.Enter or Key.KpEnter => "Enter",
            Key.Space => "Space",
            Key.Tab => "Tab",
            Key.Insert => "Insert",
            Key.Home => "Home",
            Key.End => "End",
            Key.Pageup => "PageUp",
            Key.Pagedown => "PageDown",
            Key.Up => "Up",
            Key.Down => "Down",
            Key.Left => "Left",
            Key.Right => "Right",
            Key.Plus => "Plus",
            Key.Minus => "Minus",
            _ => null
        };
    }
}
