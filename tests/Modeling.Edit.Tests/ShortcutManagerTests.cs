using Modeling.Edit.Help;
using Modeling.Edit.Preferences;
using Modeling.Edit.Shortcuts;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class ShortcutManagerTests
{
    [Fact]
    public void Defaults_CoverAllEditorActions_WithUniqueBindings_AndSpanishDisplay()
    {
        var manager = new ShortcutManager();

        var allActions = Enum.GetValues<EditorActionId>();
        Assert.Equal(allActions.Length, manager.Descriptors.Count);

        var seenBindings = new HashSet<KeyBinding>();
        foreach (var action in allActions)
        {
            var binding = manager.GetBinding(action);
            Assert.NotNull(binding);
            Assert.True(binding!.IsAssignable);
            Assert.True(seenBindings.Add(binding), $"Duplicate default shortcut '{binding}' for {action}.");
        }

        Assert.Equal("Supr", manager.GetDisplayText(EditorActionId.DeleteSelected));
        Assert.Equal("Ctrl+Z", manager.GetDisplayText(EditorActionId.Undo));
        Assert.Equal("Ctrl+Y", manager.GetDisplayText(EditorActionId.Redo));
        Assert.Equal("Ctrl+S", manager.GetDisplayText(EditorActionId.Save));
        Assert.Equal("F1", manager.GetDisplayText(EditorActionId.OpenHelp));

        // Secondary Redo shortcut Ctrl+Shift+Z resolves to Redo when unused.
        Assert.True(manager.TryResolveAction(new KeyBinding("Z", ctrl: true, shift: true), out var redoAction));
        Assert.Equal(EditorActionId.Redo, redoAction);
    }

    [Fact]
    public void KeyBinding_ParseAndDisplay_NormalizesKeysAndRejectsModifiersOrEscape()
    {
        Assert.True(KeyBinding.TryParse("Ctrl+Shift+n", out var parsed));
        Assert.Equal("Ctrl+Shift+N", parsed!.ToStorageString());
        Assert.Equal("Ctrl+Mayús+N", parsed.ToDisplayString());

        Assert.True(KeyBinding.TryParse("Supr", out var del));
        Assert.Equal("Delete", del!.ToStorageString());
        Assert.Equal("Supr", del.ToDisplayString());

        Assert.False(KeyBinding.TryParse("Escape", out _));
        Assert.False(KeyBinding.TryParse("Ctrl", out _));
        Assert.False(KeyBinding.TryParse("Ctrl+Shift", out _));
        Assert.False(KeyBinding.TryParse("", out _));
    }

    [Fact]
    public void Assign_DetectsConflicts_AndSupportsRejectSwapAndReplaceStrategies()
    {
        var manager = new ShortcutManager();
        var ctrlS = new KeyBinding("S", ctrl: true);

        // 1. RejectIfConflict reports the conflicting action without mutating.
        var rejected = manager.Assign(EditorActionId.Generate, ctrlS, ShortcutConflictStrategy.RejectIfConflict);
        Assert.False(rejected.Applied);
        Assert.NotNull(rejected.Conflict);
        Assert.Equal(EditorActionId.Save, rejected.Conflict!.ConflictingAction);
        Assert.Equal(new KeyBinding("G", ctrl: true), manager.GetBinding(EditorActionId.Generate));
        Assert.Equal(ctrlS, manager.GetBinding(EditorActionId.Save));

        // 2. SwapWithConflicting exchanges the two bindings cleanly.
        var swapped = manager.Assign(EditorActionId.Generate, ctrlS, ShortcutConflictStrategy.SwapWithConflicting);
        Assert.True(swapped.Applied);
        Assert.Equal(ctrlS, manager.GetBinding(EditorActionId.Generate));
        Assert.Equal(new KeyBinding("G", ctrl: true), manager.GetBinding(EditorActionId.Save));

        // 3. ReplaceAndClearConflicting steals the binding and leaves the previous owner unbound.
        var replaced = manager.Assign(
            EditorActionId.Validate,
            ctrlS,
            ShortcutConflictStrategy.ReplaceAndClearConflicting);
        Assert.True(replaced.Applied);
        Assert.Equal(ctrlS, manager.GetBinding(EditorActionId.Validate));
        Assert.Null(manager.GetBinding(EditorActionId.Generate));
        Assert.Equal("(Sin atajo)", manager.GetDisplayText(EditorActionId.Generate));

        // 4. ResetToDefaults restores everything.
        manager.ResetToDefaults();
        Assert.Equal(new KeyBinding("G", ctrl: true), manager.GetBinding(EditorActionId.Generate));
        Assert.Equal(ctrlS, manager.GetBinding(EditorActionId.Save));
        Assert.Equal(new KeyBinding("V", ctrl: true, shift: true), manager.GetBinding(EditorActionId.Validate));
    }

    [Fact]
    public void PreferencesPersistence_SavesAndLoadsCustomShortcutsAndConfirmBeforeDelete()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_shortcuts_{Guid.NewGuid():N}");
        string prefsPath = Path.Combine(tempDir, "editor_preferences.json");
        try
        {
            Directory.CreateDirectory(tempDir);

            var manager = new ShortcutManager();
            Assert.True(manager.Assign(EditorActionId.DeleteSelected, new KeyBinding("Backspace")).Applied);
            manager.ClearBinding(EditorActionId.AutoLayout);

            var prefs = new EditorPreferences
            {
                ConfirmBeforeDelete = false,
                Shortcuts = manager.ExportToPreferences()
            };
            EditorPreferencesStore.Save(prefsPath, prefs);

            var reloadedPrefs = EditorPreferencesStore.LoadOrDefault(prefsPath);
            Assert.False(reloadedPrefs.ConfirmBeforeDelete);

            var reloadedManager = new ShortcutManager();
            reloadedManager.LoadFromPreferences(reloadedPrefs.Shortcuts);

            Assert.Equal(new KeyBinding("Backspace"), reloadedManager.GetBinding(EditorActionId.DeleteSelected));
            Assert.Equal("Retroceso", reloadedManager.GetDisplayText(EditorActionId.DeleteSelected));
            Assert.Null(reloadedManager.GetBinding(EditorActionId.AutoLayout));
            Assert.Equal(new KeyBinding("Z", ctrl: true), reloadedManager.GetBinding(EditorActionId.Undo));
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
    public void HelpGuideAndTooltips_ReflectCurrentActiveShortcuts_AndExplainHowToChangeThem()
    {
        var manager = new ShortcutManager();
        Assert.True(manager.Assign(EditorActionId.DeleteSelected, new KeyBinding("D", ctrl: true, shift: true)).Applied);
        Assert.True(manager.Assign(EditorActionId.Save, new KeyBinding("F2")).Applied);

        string guide = EditorCopy.BuildHelpGuideText(manager);
        Assert.Contains("Ctrl+Mayús+D", guide);
        Assert.Contains("F2", guide);
        Assert.Contains("Atajos", guide);
        Assert.Contains("combinación", guide, StringComparison.OrdinalIgnoreCase);

        string saveTooltip = EditorCopy.FormatTooltipWithShortcut(EditorCopy.TooltipSave, manager, EditorActionId.Save);
        Assert.EndsWith("(F2)", saveTooltip);
    }

    [Fact]
    public void ResetActionToDefault_RestoresSingleAction_AndHandlesConflictWithOtherAction()
    {
        var manager = new ShortcutManager();
        Assert.True(manager.IsDefault(EditorActionId.Save));
        Assert.True(manager.IsDefault(EditorActionId.Generate));

        // Customize two unrelated actions.
        Assert.True(manager.Assign(EditorActionId.Save, new KeyBinding("F2")).Applied);
        Assert.True(manager.Assign(EditorActionId.AutoLayout, new KeyBinding("F3")).Applied);
        Assert.False(manager.IsDefault(EditorActionId.Save));
        Assert.False(manager.IsDefault(EditorActionId.AutoLayout));

        // Resetting Save restores only Save, leaving AutoLayout customized.
        var restored = manager.ResetActionToDefault(EditorActionId.Save);
        Assert.True(restored.Applied);
        Assert.True(manager.IsDefault(EditorActionId.Save));
        Assert.Equal(new KeyBinding("S", ctrl: true), manager.GetBinding(EditorActionId.Save));
        Assert.Equal(new KeyBinding("F3"), manager.GetBinding(EditorActionId.AutoLayout));

        // If another action now holds Save's default (Ctrl+S), ResetActionToDefault reports the conflict.
        Assert.True(manager.Assign(EditorActionId.Generate, new KeyBinding("S", ctrl: true), ShortcutConflictStrategy.SwapWithConflicting).Applied);
        var conflictResult = manager.ResetActionToDefault(EditorActionId.Save, ShortcutConflictStrategy.RejectIfConflict);
        Assert.False(conflictResult.Applied);
        Assert.NotNull(conflictResult.Conflict);
        Assert.Equal(EditorActionId.Generate, conflictResult.Conflict!.ConflictingAction);

        // Resolving via Swap restores both cleanly.
        var swappedBack = manager.ResetActionToDefault(EditorActionId.Save, ShortcutConflictStrategy.SwapWithConflicting);
        Assert.True(swappedBack.Applied);
        Assert.True(manager.IsDefault(EditorActionId.Save));
        Assert.True(manager.IsDefault(EditorActionId.Generate));
    }
}
