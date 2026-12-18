#nullable enable
using System;
using System.IO;
using Godot;
using Modeling.Core.Validation;
using Modeling.Edit.Generation;
using Modeling.Edit.Help;
using Modeling.Edit.Onboarding;
using Modeling.Edit.Validation;

namespace Game.Editor;

/// <summary>
/// Thin Godot UI helpers for the "Primeros pasos" progress strip and the Stage C
/// bottom validation + generation results panel.
/// </summary>
public sealed class GenerationPanelView
{
    private static readonly Color StepDoneColor = new(0.45f, 0.86f, 0.56f);
    private static readonly Color StepCurrentColor = new(1.00f, 0.84f, 0.36f);
    private static readonly Color StepPendingColor = new(0.65f, 0.69f, 0.75f);

    private static readonly Color ErrorTextColor = new(1.00f, 0.52f, 0.52f);
    private static readonly Color WarningTextColor = new(1.00f, 0.82f, 0.38f);
    private static readonly Color SuccessTextColor = new(0.48f, 0.90f, 0.58f);
    private static readonly Color InfoTextColor = new(0.84f, 0.88f, 0.93f);
    private static readonly Color MutedTextColor = new(0.68f, 0.72f, 0.78f);

    private readonly HFlowContainer _firstStepsList;
    private readonly Label _firstStepsHintLabel;
    private readonly Label _validationSummaryLabel;
    private readonly Label _outputFolderLabel;
    private readonly Button _openFolderButton;
    private readonly VBoxContainer _diagnosticsList;
    private readonly Action<DiagnosticNavigationTarget> _onNavigateToTarget;
    private readonly Action<string> _onOpenFolder;

    private string? _lastOpenableFolder;

    public GenerationPanelView(
        HFlowContainer firstStepsList,
        Label firstStepsHintLabel,
        Label validationSummaryLabel,
        Label outputFolderLabel,
        Button openFolderButton,
        VBoxContainer diagnosticsList,
        Action<DiagnosticNavigationTarget> onNavigateToTarget,
        Action<string> onOpenFolder)
    {
        _firstStepsList = firstStepsList;
        _firstStepsHintLabel = firstStepsHintLabel;
        _validationSummaryLabel = validationSummaryLabel;
        _outputFolderLabel = outputFolderLabel;
        _openFolderButton = openFolderButton;
        _diagnosticsList = diagnosticsList;
        _onNavigateToTarget = onNavigateToTarget;
        _onOpenFolder = onOpenFolder;

        _openFolderButton.TooltipText = EditorCopy.TooltipOpenOutputFolder;
        _openFolderButton.Pressed += () =>
        {
            if (!string.IsNullOrWhiteSpace(_lastOpenableFolder))
            {
                _onOpenFolder(_lastOpenableFolder);
            }
        };
    }

    public void RenderFirstSteps(FirstStepsState state)
    {
        ClearChildren(_firstStepsList);

        foreach (var step in state.Steps)
        {
            string prefix = step.IsCompleted ? "✓" : step.IsCurrent ? "▶" : "○";
            var chip = new Label
            {
                Text = $"{prefix} {step.StepNumber}. {step.Title}",
                TooltipText = step.Hint,
                MouseFilter = Control.MouseFilterEnum.Stop
            };

            Color color = step.IsCompleted
                ? StepDoneColor
                : step.IsCurrent
                    ? StepCurrentColor
                    : StepPendingColor;
            chip.AddThemeColorOverride("font_color", color);
            _firstStepsList.AddChild(chip);
        }

        _firstStepsHintLabel.Text = state.SummaryText;
        _firstStepsHintLabel.TooltipText = state.SummaryText;
        _firstStepsHintLabel.AddThemeColorOverride("font_color", state.AllCompleted ? StepDoneColor : StepCurrentColor);
    }

    public void UpdateConfiguredDestination(GenerationConfigEntry? activeConfig)
    {
        if (activeConfig is null)
        {
            _outputFolderLabel.Text = "Destino de generación: sin configurar (se te preguntará al pulsar «Generar»)";
            _outputFolderLabel.TooltipText = _outputFolderLabel.Text;
            _outputFolderLabel.AddThemeColorOverride("font_color", MutedTextColor);
            _lastOpenableFolder = null;
            _openFolderButton.Disabled = true;
            return;
        }

        string targetName = EditorGenerationService.FormatTargetFriendlyName(activeConfig.GenModel.Target);
        string text = $"Destino ({targetName}): {activeConfig.ResolvedOutputDirectory}";
        _outputFolderLabel.Text = text;
        _outputFolderLabel.TooltipText = text;
        _outputFolderLabel.AddThemeColorOverride("font_color", InfoTextColor);

        bool exists = Directory.Exists(activeConfig.ResolvedOutputDirectory);
        _lastOpenableFolder = activeConfig.ResolvedOutputDirectory;
        _openFolderButton.Disabled = !exists;
    }

    public void ResetPanel(GenerationConfigEntry? activeConfig)
    {
        _validationSummaryLabel.Text = "Validación: pulsa «Validar» o «Generar» para comprobar el modelo.";
        _validationSummaryLabel.AddThemeColorOverride("font_color", MutedTextColor);
        UpdateConfiguredDestination(activeConfig);
        ClearChildren(_diagnosticsList);
    }

    public void RenderValidationReport(EditorValidationReport report, GenerationConfigEntry? activeConfig)
    {
        UpdateConfiguredDestination(activeConfig);
        ClearChildren(_diagnosticsList);

        if (report.HasErrors)
        {
            _validationSummaryLabel.Text =
                $"✕ {report.ErrorCount} error(es)" +
                (report.WarningCount > 0 ? $" y {report.WarningCount} aviso(s)" : string.Empty) +
                " — haz clic en un error para ir al elemento";
            _validationSummaryLabel.AddThemeColorOverride("font_color", ErrorTextColor);
        }
        else if (report.WarningCount > 0)
        {
            _validationSummaryLabel.Text = $"✓ Modelo válido con {report.WarningCount} aviso(s)";
            _validationSummaryLabel.AddThemeColorOverride("font_color", WarningTextColor);
        }
        else
        {
            _validationSummaryLabel.Text = "✓ Modelo válido (0 errores, 0 avisos)";
            _validationSummaryLabel.AddThemeColorOverride("font_color", SuccessTextColor);
            AddInfoRow("Todo está correcto. Ya puedes pulsar «Generar» para crear o actualizar el código.", SuccessTextColor);
            return;
        }

        AddDiagnosticsRows(report);
    }

    public void RenderGenerationReport(EditorGenerationReport report)
    {
        ClearChildren(_diagnosticsList);

        string targetName = EditorGenerationService.FormatTargetFriendlyName(report.Target);
        _lastOpenableFolder = report.OutputDirectory;
        _openFolderButton.Disabled = !Directory.Exists(report.OutputDirectory);

        if (!report.Succeeded)
        {
            _validationSummaryLabel.Text =
                $"✕ No se generó código: hay {report.Validation.ErrorCount} error(es) — haz clic abajo para ir al elemento";
            _validationSummaryLabel.AddThemeColorOverride("font_color", ErrorTextColor);

            string destText = $"No se escribió nada en {report.OutputDirectory} por errores de validación.";
            _outputFolderLabel.Text = destText;
            _outputFolderLabel.TooltipText = destText;
            _outputFolderLabel.AddThemeColorOverride("font_color", ErrorTextColor);

            AddDiagnosticsRows(report.Validation);
            return;
        }

        _validationSummaryLabel.Text = report.Validation.WarningCount > 0
            ? $"✓ Código generado con {report.Validation.WarningCount} aviso(s)"
            : "✓ Código generado correctamente";
        _validationSummaryLabel.AddThemeColorOverride("font_color", SuccessTextColor);

        string countsSummary =
            $"Creados: {report.CreatedCount} | Cambiados: {report.ModifiedCount} | Sin cambios: {report.UnchangedCount} | Borrados: {report.DeletedCount}";
        string headerDest = $"Generado ({targetName}) en: {report.OutputDirectory} — {countsSummary}";
        _outputFolderLabel.Text = headerDest;
        _outputFolderLabel.TooltipText = headerDest;
        _outputFolderLabel.AddThemeColorOverride("font_color", SuccessTextColor);

        // Prominent result summary card with exact folder path, counts, and "Abrir carpeta" button
        var summaryCard = new PanelContainer();
        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        summaryCard.AddChild(vbox);

        var pathLine = new Label
        {
            Text = $"Carpeta de salida: {report.OutputDirectory}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        pathLine.AddThemeColorOverride("font_color", SuccessTextColor);
        vbox.AddChild(pathLine);

        var detailLine = new Label
        {
            Text = $"Tipo de código: {targetName}   •   {countsSummary}",
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        detailLine.AddThemeColorOverride("font_color", InfoTextColor);
        vbox.AddChild(detailLine);

        var actionsRow = new HBoxContainer();
        var openBtn = new Button
        {
            Text = "Abrir carpeta",
            TooltipText = EditorCopy.TooltipOpenOutputFolder
        };
        string folderToOpen = report.OutputDirectory;
        openBtn.Pressed += () => _onOpenFolder(folderToOpen);
        actionsRow.AddChild(openBtn);
        vbox.AddChild(actionsRow);

        _diagnosticsList.AddChild(summaryCard);

        if (report.Validation.Items.Count > 0)
        {
            AddDiagnosticsRows(report.Validation);
        }
    }

    private void AddDiagnosticsRows(EditorValidationReport report)
    {
        foreach (var item in report.Items)
        {
            bool isError = item.Diagnostic.Severity == ValidationSeverity.Error;
            string badge = isError ? "[ERROR]" : "[AVISO]";
            string text = $"{badge} {item.DisplayLocation}: {item.Diagnostic.Message}";

            var btn = new Button
            {
                Text = text,
                Alignment = HorizontalAlignment.Left,
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                AutowrapMode = TextServer.AutowrapMode.WordSmart,
                TooltipText = item.ClassId is not null
                    ? $"Haz clic para ir directamente a {item.DisplayLocation}."
                    : item.Diagnostic.Message
            };
            btn.AddThemeColorOverride("font_color", isError ? ErrorTextColor : WarningTextColor);

            var captured = item;
            btn.Pressed += () => _onNavigateToTarget(captured);
            _diagnosticsList.AddChild(btn);
        }
    }

    private void AddInfoRow(string text, Color color)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        label.AddThemeColorOverride("font_color", color);
        _diagnosticsList.AddChild(label);
    }

    private static void ClearChildren(Node parent)
    {
        var children = parent.GetChildren();
        foreach (Node child in children)
        {
            parent.RemoveChild(child);
            child.QueueFree();
        }
    }
}
