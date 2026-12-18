#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Modeling.Edit;
using Modeling.Edit.Diagram;
using Modeling.Edit.Generation;
using Modeling.Edit.Help;
using Modeling.Edit.Layout;
using Modeling.Edit.Onboarding;
using Modeling.Edit.Preferences;
using Modeling.Edit.Validation;
using Modeling.Generation.Config;

namespace Game.Editor;

/// <summary>
/// Self-explanatory visual model editor scene controller (Stages A + B + C) over ModelEditingService
/// and EditorGenerationService. All modeling, layout, validation, and in-process generation logic
/// stays in pure C# libraries without Godot or ECS.
/// </summary>
public partial class ModelEditor : Control
{
    private const float DimmedConnectionActivityAmount = 0.88f;
    private const string InventorySampleRelativePath = "samples/Pilot.Inventory/inventory.model.json";

    private static readonly Color InheritanceColor = new(0.30f, 0.64f, 1.00f);
    private static readonly Color ReferenceColor = new(0.35f, 0.85f, 0.50f);
    private static readonly Color ContainmentColor = new(1.00f, 0.72f, 0.30f);
    private static readonly Color DerivedReferenceColor = new(0.62f, 0.72f, 0.84f);
    private static readonly Color MarkerColor = new(0.78f, 0.49f, 1.00f);
    private static readonly Color DimmedConnectionTargetColor = new(0.22f, 0.25f, 0.30f, 0.14f);

    private static readonly Color TitlebarConcreteColor = new(0.18f, 0.36f, 0.31f);
    private static readonly Color TitlebarAbstractColor = new(0.20f, 0.38f, 0.58f);
    private static readonly Color TitlebarMarkerColor = new(0.42f, 0.25f, 0.56f);

    private static readonly Color AttributeTextColor = new(0.92f, 0.94f, 0.96f);
    private static readonly Color ValueRelationTextColor = new(0.68f, 0.90f, 0.95f);
    private static readonly Color MutedTextColor = new(0.68f, 0.71f, 0.76f);

    private static readonly Color StatusNormalColor = new(0.90f, 0.93f, 0.96f);
    private static readonly Color StatusWarningColor = new(1.00f, 0.82f, 0.36f);

    private readonly ModelEditingService _editingService = new();
    private readonly EditorGenerationService _generationService = new();
    private readonly Dictionary<StringName, string> _classIdByNodeName = new();
    private readonly Dictionary<string, StringName> _nodeNamesByClassId = new(StringComparer.Ordinal);
    private readonly Dictionary<string, GraphNode> _graphNodesByClassId = new(StringComparer.Ordinal);

    private VBoxContainer _rootLayout = null!;
    private Button _newModelButton = null!;
    private Button _openButton = null!;
    private Button _addClassButton = null!;
    private Button _saveButton = null!;
    private Button _autoLayoutButton = null!;
    private Button _validateButton = null!;
    private Button _generateButton = null!;
    private Button _destinationButton = null!;
    private Label _pathLabel = null!;
    private Button _firstStepsToggleButton = null!;
    private Button _helpButton = null!;
    private HFlowContainer _legendBar = null!;

    private Control _firstStepsPanel = null!;
    private HFlowContainer _firstStepsList = null!;
    private Button _hideFirstStepsButton = null!;
    private Label _firstStepsHintLabel = null!;

    private Control _welcomeOverlay = null!;
    private Label _welcomeTitle = null!;
    private Label _welcomeSubtitle = null!;
    private Label _welcomeHint = null!;
    private Button _welcomeNewButton = null!;
    private Button _welcomeOpenButton = null!;
    private Button _welcomeSampleButton = null!;

    private VSplitContainer _workspaceSplit = null!;
    private GraphEdit _graphEdit = null!;
    private Control _emptyCanvasHint = null!;
    private Label _emptyCanvasLabel = null!;
    private VBoxContainer _inspectorContent = null!;
    private Label _validationSummaryLabel = null!;
    private Label _outputFolderLabel = null!;
    private Button _openOutputFolderButton = null!;
    private VBoxContainer _diagnosticsList = null!;
    private Label _statusLabel = null!;

    private FileDialog _openFileDialog = null!;
    private FileDialog _saveFileDialog = null!;
    private FileDialog _outputDirDialog = null!;
    private ConfirmationDialog _confirmDeleteDialog = null!;
    private AcceptDialog _helpDialog = null!;
    private Label _helpLabel = null!;

    private ConfirmationDialog _generateConfigDialog = null!;
    private Control _existingConfigRow = null!;
    private OptionButton _existingProfileOption = null!;
    private Control _customConfigSection = null!;
    private LineEdit _folderLineEdit = null!;
    private Button _browseFolderButton = null!;
    private OptionButton _targetOption = null!;
    private Label _targetDescLabel = null!;
    private Label _previewOutputLabel = null!;

    private ClassInspectorView _inspector = null!;
    private GenerationPanelView _generationPanel = null!;
    private EditorPreferences _preferences = new();
    private string _preferencesPath = string.Empty;

    private DiagramSnapshot? _lastSnapshot;
    private string? _selectedClassId;
    private string? _highlightedMemberId;
    private Action? _pendingDeleteAction;
    private bool _isRendering;

    private List<GenerationConfigEntry> _discoveredConfigs = [];
    private GenerationConfigEntry? _activeGenConfig;
    private bool _generateAfterSave;
    private bool _generateAfterConfig;

    public override void _Ready()
    {
        _rootLayout = GetNode<VBoxContainer>("RootLayout");
        _newModelButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/NewModelButton");
        _openButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/OpenButton");
        _addClassButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/AddClassButton");
        _saveButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/SaveButton");
        _autoLayoutButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/AutoLayoutButton");
        _validateButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/ValidateButton");
        _generateButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/GenerateButton");
        _destinationButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/DestinationButton");
        _pathLabel = GetNode<Label>("RootLayout/TopBarPanel/TopBarColumn/TopBar/PathLabel");
        _firstStepsToggleButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/FirstStepsToggleButton");
        _helpButton = GetNode<Button>("RootLayout/TopBarPanel/TopBarColumn/TopBar/HelpButton");
        _legendBar = GetNode<HFlowContainer>("RootLayout/TopBarPanel/TopBarColumn/LegendBar");

        _firstStepsPanel = GetNode<Control>("RootLayout/FirstStepsPanel");
        _firstStepsList = GetNode<HFlowContainer>("RootLayout/FirstStepsPanel/FirstStepsVBox/FirstStepsHeader/FirstStepsList");
        _hideFirstStepsButton = GetNode<Button>("RootLayout/FirstStepsPanel/FirstStepsVBox/FirstStepsHeader/HideFirstStepsButton");
        _firstStepsHintLabel = GetNode<Label>("RootLayout/FirstStepsPanel/FirstStepsVBox/FirstStepsHintLabel");

        _welcomeOverlay = GetNode<Control>("RootLayout/WorkspaceStack/WelcomeOverlay");
        _welcomeTitle = GetNode<Label>("RootLayout/WorkspaceStack/WelcomeOverlay/WelcomeCard/WelcomeMargin/WelcomeVBox/WelcomeTitle");
        _welcomeSubtitle = GetNode<Label>("RootLayout/WorkspaceStack/WelcomeOverlay/WelcomeCard/WelcomeMargin/WelcomeVBox/WelcomeSubtitle");
        _welcomeHint = GetNode<Label>("RootLayout/WorkspaceStack/WelcomeOverlay/WelcomeCard/WelcomeMargin/WelcomeVBox/WelcomeHint");
        _welcomeNewButton = GetNode<Button>("RootLayout/WorkspaceStack/WelcomeOverlay/WelcomeCard/WelcomeMargin/WelcomeVBox/WelcomeButtons/WelcomeNewButton");
        _welcomeOpenButton = GetNode<Button>("RootLayout/WorkspaceStack/WelcomeOverlay/WelcomeCard/WelcomeMargin/WelcomeVBox/WelcomeButtons/WelcomeOpenButton");
        _welcomeSampleButton = GetNode<Button>("RootLayout/WorkspaceStack/WelcomeOverlay/WelcomeCard/WelcomeMargin/WelcomeVBox/WelcomeButtons/WelcomeSampleButton");

        _workspaceSplit = GetNode<VSplitContainer>("RootLayout/WorkspaceStack/WorkspaceSplit");
        _graphEdit = GetNode<GraphEdit>("RootLayout/WorkspaceStack/WorkspaceSplit/MainSplit/GraphContainer/GraphEdit");
        _emptyCanvasHint = GetNode<Control>("RootLayout/WorkspaceStack/WorkspaceSplit/MainSplit/GraphContainer/EmptyCanvasHint");
        _emptyCanvasLabel = GetNode<Label>("RootLayout/WorkspaceStack/WorkspaceSplit/MainSplit/GraphContainer/EmptyCanvasHint/EmptyCanvasLabel");
        _inspectorContent = GetNode<VBoxContainer>("RootLayout/WorkspaceStack/WorkspaceSplit/MainSplit/InspectorPanel/InspectorScroll/InspectorContent");
        _validationSummaryLabel = GetNode<Label>("RootLayout/WorkspaceStack/WorkspaceSplit/BottomPanel/BottomVBox/BottomHeader/ValidationSummaryLabel");
        _outputFolderLabel = GetNode<Label>("RootLayout/WorkspaceStack/WorkspaceSplit/BottomPanel/BottomVBox/BottomHeader/OutputFolderLabel");
        _openOutputFolderButton = GetNode<Button>("RootLayout/WorkspaceStack/WorkspaceSplit/BottomPanel/BottomVBox/BottomHeader/OpenOutputFolderButton");
        _diagnosticsList = GetNode<VBoxContainer>("RootLayout/WorkspaceStack/WorkspaceSplit/BottomPanel/BottomVBox/DiagnosticsScroll/DiagnosticsList");
        _statusLabel = GetNode<Label>("RootLayout/StatusBarPanel/StatusLabel");

        _openFileDialog = GetNode<FileDialog>("OpenFileDialog");
        _saveFileDialog = GetNode<FileDialog>("SaveFileDialog");
        _outputDirDialog = GetNode<FileDialog>("OutputDirDialog");
        _confirmDeleteDialog = GetNode<ConfirmationDialog>("ConfirmDeleteDialog");
        _helpDialog = GetNode<AcceptDialog>("HelpDialog");
        _helpLabel = GetNode<Label>("HelpDialog/HelpScroll/HelpLabel");

        _generateConfigDialog = GetNode<ConfirmationDialog>("GenerateConfigDialog");
        _existingConfigRow = GetNode<Control>("GenerateConfigDialog/ConfigVBox/ExistingRow");
        _existingProfileOption = GetNode<OptionButton>("GenerateConfigDialog/ConfigVBox/ExistingRow/ExistingProfileOption");
        _customConfigSection = GetNode<Control>("GenerateConfigDialog/ConfigVBox/CustomSection");
        _folderLineEdit = GetNode<LineEdit>("GenerateConfigDialog/ConfigVBox/CustomSection/FolderRow/FolderLineEdit");
        _browseFolderButton = GetNode<Button>("GenerateConfigDialog/ConfigVBox/CustomSection/FolderRow/BrowseFolderButton");
        _targetOption = GetNode<OptionButton>("GenerateConfigDialog/ConfigVBox/CustomSection/TargetOption");
        _targetDescLabel = GetNode<Label>("GenerateConfigDialog/ConfigVBox/CustomSection/TargetDescLabel");
        _previewOutputLabel = GetNode<Label>("GenerateConfigDialog/ConfigVBox/PreviewOutputLabel");

        // Guarantee full-window responsive layout regardless of initial viewport size.
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _rootLayout.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);

        _preferencesPath = Path.Combine(OS.GetUserDataDir(), "editor_preferences.json");
        _preferences = EditorPreferencesStore.LoadOrDefault(_preferencesPath);

        _inspector = new ClassInspectorView(
            _inspectorContent,
            _editingService,
            SetStatus,
            RequestDeleteConfirmation);

        _generationPanel = new GenerationPanelView(
            _firstStepsList,
            _firstStepsHintLabel,
            _validationSummaryLabel,
            _outputFolderLabel,
            _openOutputFolderButton,
            _diagnosticsList,
            NavigateToDiagnostic,
            OpenFolderInFileManager);

        ConfigureCopyAndTooltips();
        PopulateLegend();
        ConfigureGraphEdit();
        ConfigureDialogs();

        _newModelButton.Pressed += OnNewModelButtonPressed;
        _openButton.Pressed += OnOpenButtonPressed;
        _addClassButton.Pressed += OnAddClassButtonPressed;
        _saveButton.Pressed += OnSaveButtonPressed;
        _autoLayoutButton.Pressed += OnAutoLayoutButtonPressed;
        _validateButton.Pressed += OnValidateButtonPressed;
        _generateButton.Pressed += OnGenerateButtonPressed;
        _destinationButton.Pressed += OnDestinationButtonPressed;
        _firstStepsToggleButton.Pressed += OnToggleFirstStepsPressed;
        _hideFirstStepsButton.Pressed += OnHideFirstStepsPressed;
        _helpButton.Pressed += OnHelpButtonPressed;

        _welcomeNewButton.Pressed += OnNewModelButtonPressed;
        _welcomeOpenButton.Pressed += OnOpenButtonPressed;
        _welcomeSampleButton.Pressed += OnOpenInventorySamplePressed;

        _openFileDialog.FileSelected += OnOpenFileSelected;
        _saveFileDialog.FileSelected += OnSaveFileSelected;
        _outputDirDialog.DirSelected += OnOutputDirSelected;
        _confirmDeleteDialog.Confirmed += OnDeleteConfirmed;

        _existingProfileOption.ItemSelected += _ => UpdateGenerateConfigDialogState();
        _targetOption.ItemSelected += _ => UpdateGenerateConfigDialogState();
        _folderLineEdit.TextChanged += _ => UpdateGenerateConfigDialogState();
        _browseFolderButton.Pressed += OnBrowseOutputFolderPressed;
        _generateConfigDialog.Confirmed += OnGenerateConfigConfirmed;

        _graphEdit.NodeSelected += OnGraphNodeSelected;
        _graphEdit.NodeDeselected += OnGraphNodeDeselected;

        _editingService.Changed += OnModelChanged;
        _editingService.DirtyStateChanged += OnDirtyStateChanged;

        UpdateWorkspaceVisibility();
        UpdateHeaderState();
        _inspector.Render(null);
        TryLoadFromCommandLineArgs();
    }

    public override void _ExitTree()
    {
        _editingService.Changed -= OnModelChanged;
        _editingService.DirtyStateChanged -= OnDirtyStateChanged;
    }

    public void OpenModelFile(string path)
    {
        try
        {
            _selectedClassId = null;
            _highlightedMemberId = null;
            _editingService.LoadFromFile(path);
            RememberOpenedDirectory(_editingService.ModelPath ?? path);
            RefreshGenerationConfigsForCurrentModel();
            _generationPanel.ResetPanel(_activeGenConfig);

            var snapshot = _editingService.BuildDiagramProjection();
            SetStatus(
                $"Modelo '{snapshot.PackageName}' abierto ({snapshot.Nodes.Count} clases, {snapshot.Edges.Count} conexiones). Haz clic en una caja para editarla.",
                isWarning: false);
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo abrir el modelo: {ex.Message}", isWarning: true);
            GD.PushError($"[ModelEditor] Error loading model '{path}': {ex}");
        }
    }

    private void ConfigureCopyAndTooltips()
    {
        _newModelButton.TooltipText = EditorCopy.TooltipNewModel;
        _openButton.TooltipText = EditorCopy.TooltipOpenModel;
        _addClassButton.TooltipText = EditorCopy.TooltipAddClass;
        _saveButton.TooltipText = EditorCopy.TooltipSave;
        _autoLayoutButton.TooltipText = EditorCopy.TooltipAutoLayout;
        _validateButton.TooltipText = EditorCopy.TooltipValidate;
        _generateButton.TooltipText = EditorCopy.TooltipGenerate;
        _destinationButton.TooltipText = EditorCopy.TooltipDestination;
        _firstStepsToggleButton.TooltipText = EditorCopy.TooltipFirstStepsToggle;
        _helpButton.TooltipText = EditorCopy.TooltipHelp;

        _welcomeTitle.Text = EditorCopy.WelcomeTitle;
        _welcomeSubtitle.Text = EditorCopy.WelcomeSubtitle;
        _welcomeSubtitle.AddThemeColorOverride("font_color", AttributeTextColor);
        _welcomeHint.Text = EditorCopy.WelcomeHint;
        _welcomeHint.AddThemeColorOverride("font_color", MutedTextColor);

        _welcomeNewButton.TooltipText = EditorCopy.TooltipNewModel;
        _welcomeOpenButton.TooltipText = EditorCopy.TooltipOpenModel;
        _welcomeSampleButton.TooltipText =
            "Abre el modelo de ejemplo de Inventario (Personaje, Objeto, Equipamiento y Gremio) para explorar cómo funciona.";

        string samplePath = ResolveInventorySamplePath();
        _welcomeSampleButton.Disabled = !File.Exists(samplePath);

        _emptyCanvasLabel.Text = EditorCopy.EmptyModelCanvasHint;
        _emptyCanvasLabel.AddThemeColorOverride("font_color", MutedTextColor);

        _helpDialog.Title = EditorCopy.HelpDialogTitle;
        _helpLabel.Text = EditorCopy.HelpGuideText;

        _targetOption.Clear();
        _targetOption.AddItem(EditorGenerationService.FormatTargetFriendlyName(GenerationTarget.MinimalOop));
        _targetOption.AddItem(EditorGenerationService.FormatTargetFriendlyName(GenerationTarget.FrifloEcs));
        _targetDescLabel.AddThemeColorOverride("font_color", MutedTextColor);
    }

    private void PopulateLegend()
    {
        AddLegendChip(EditorCopy.LegendInheritanceText, InheritanceColor, EditorCopy.LegendInheritanceTooltip);
        AddLegendChip(EditorCopy.LegendReferenceText, ReferenceColor, EditorCopy.LegendReferenceTooltip);
        AddLegendChip(EditorCopy.LegendContainmentText, ContainmentColor, EditorCopy.LegendContainmentTooltip);
        AddLegendChip(EditorCopy.LegendDerivedText, DerivedReferenceColor, EditorCopy.LegendDerivedTooltip);
        AddLegendChip(EditorCopy.LegendMarkerText, MarkerColor, EditorCopy.LegendMarkerTooltip);

        var tipHint = new Label { Text = "(Pasa el ratón por cada color para ver qué significa)" };
        tipHint.AddThemeColorOverride("font_color", MutedTextColor);
        _legendBar.AddChild(tipHint);
    }

    private void AddLegendChip(string text, Color color, string tooltip)
    {
        var label = new Label
        {
            Text = text,
            TooltipText = tooltip,
            MouseFilter = MouseFilterEnum.Stop,
            MouseDefaultCursorShape = CursorShape.Help
        };
        label.AddThemeColorOverride("font_color", color);
        _legendBar.AddChild(label);
    }

    private void ConfigureGraphEdit()
    {
        _graphEdit.RightDisconnects = false;
        _graphEdit.SnappingEnabled = true;
        _graphEdit.SnappingDistance = 20;
        _graphEdit.ShowGrid = true;
        _graphEdit.MinimapEnabled = true;
        _graphEdit.ConnectionLinesThickness = 3.0f;
        _graphEdit.AddThemeColorOverride("activity", DimmedConnectionTargetColor);
    }

    private void ConfigureDialogs()
    {
        _openFileDialog.FileMode = FileDialog.FileModeEnum.OpenFile;
        _openFileDialog.Access = FileDialog.AccessEnum.Filesystem;
        _openFileDialog.Filters = ["*.model.json ; Modelos (*.model.json)"];

        _saveFileDialog.FileMode = FileDialog.FileModeEnum.SaveFile;
        _saveFileDialog.Access = FileDialog.AccessEnum.Filesystem;
        _saveFileDialog.Filters = ["*.model.json ; Modelos (*.model.json)"];

        _outputDirDialog.FileMode = FileDialog.FileModeEnum.OpenDir;
        _outputDirDialog.Access = FileDialog.AccessEnum.Filesystem;

        ApplyInitialDialogDirectory(_openFileDialog);
        ApplyInitialDialogDirectory(_saveFileDialog);

        _confirmDeleteDialog.OkButtonText = "Borrar";
        _confirmDeleteDialog.CancelButtonText = "Cancelar";
    }

    private void ApplyInitialDialogDirectory(FileDialog dialog)
    {
        string samplesDir = ProjectSettings.GlobalizePath("res://samples");
        string rootDir = ProjectSettings.GlobalizePath("res://");
        dialog.CurrentDir = EditorPreferencesStore.ResolveInitialDirectory(
            _preferences.LastOpenedDirectory,
            samplesDir,
            rootDir);
    }

    private void RememberOpenedDirectory(string filePath)
    {
        string? directory = Path.GetDirectoryName(Path.GetFullPath(filePath));
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
        {
            return;
        }

        _preferences.LastOpenedDirectory = directory;
        _openFileDialog.CurrentDir = directory;
        _saveFileDialog.CurrentDir = directory;
        SavePreferencesSafe();
    }

    private void SavePreferencesSafe()
    {
        try
        {
            EditorPreferencesStore.Save(_preferencesPath, _preferences);
        }
        catch (Exception ex)
        {
            GD.PushWarning($"[ModelEditor] Could not persist preferences: {ex.Message}");
        }
    }

    private string ResolveInventorySamplePath() =>
        Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), InventorySampleRelativePath));

    private void TryLoadFromCommandLineArgs()
    {
        string[] userArgs = OS.GetCmdlineUserArgs();
        for (int i = 0; i < userArgs.Length - 1; i++)
        {
            if (string.Equals(userArgs[i], "--model", StringComparison.Ordinal))
            {
                string rawPath = userArgs[i + 1];
                string resolved = Path.IsPathRooted(rawPath)
                    ? rawPath
                    : Path.GetFullPath(Path.Combine(ProjectSettings.GlobalizePath("res://"), rawPath));
                OpenModelFile(resolved);
                return;
            }
        }
    }

    private void OnNewModelButtonPressed()
    {
        _selectedClassId = null;
        _highlightedMemberId = null;
        _discoveredConfigs = [];
        _activeGenConfig = null;
        _editingService.CreateNew("MiModelo");
        _generationPanel.ResetPanel(null);
        UpdateHeaderState();
        SetStatus("Modelo nuevo creado. Sigue la guía de Primeros pasos o pulsa «+ Nueva clase» arriba.", isWarning: false);
    }

    private void OnOpenButtonPressed()
    {
        ApplyInitialDialogDirectory(_openFileDialog);
        _openFileDialog.PopupCentered();
    }

    private void OnOpenInventorySamplePressed()
    {
        string samplePath = ResolveInventorySamplePath();
        if (!File.Exists(samplePath))
        {
            SetStatus("No se encontró el ejemplo de Inventario en el proyecto.", isWarning: true);
            return;
        }

        OpenModelFile(samplePath);
    }

    private void OnAddClassButtonPressed()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        try
        {
            var result = _editingService.AddClass();
            SelectClass(result.ElementId);
            SetStatus("Clase nueva añadida. Cambia su nombre y pulsa «+ Atributo» o «+ Referencia» a la derecha.", isWarning: false);
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo añadir la clase: {ex.Message}", isWarning: true);
        }
    }

    private void OnSaveButtonPressed()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        _generateAfterSave = false;
        if (string.IsNullOrWhiteSpace(_editingService.ModelPath))
        {
            OpenSaveAsDialog();
            return;
        }

        SaveToCurrentPath();
    }

    private void OpenSaveAsDialog()
    {
        ApplyInitialDialogDirectory(_saveFileDialog);
        _saveFileDialog.CurrentFile = "mi_modelo.model.json";
        _saveFileDialog.PopupCentered();
    }

    private void SaveToCurrentPath()
    {
        try
        {
            var saveResult = _editingService.Save();
            RememberOpenedDirectory(saveResult.ModelPath);
            string backupInfo = saveResult.ModelBackupPath is not null
                ? " Se ha conservado una copia de seguridad de la versión anterior."
                : string.Empty;
            SetStatus($"Modelo guardado correctamente.{backupInfo}", isWarning: false);
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo guardar: {ex.Message}", isWarning: true);
            GD.PushError($"[ModelEditor] Error saving model: {ex}");
        }
    }

    private void OnSaveFileSelected(string path)
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        try
        {
            var saveResult = _editingService.SaveAs(path);
            RememberOpenedDirectory(saveResult.ModelPath);
            RefreshGenerationConfigsForCurrentModel();
            UpdateHeaderState();

            string backupInfo = saveResult.ModelBackupPath is not null
                ? " Se ha conservado una copia de seguridad de la versión anterior."
                : string.Empty;
            SetStatus($"Modelo guardado en '{Path.GetFileName(saveResult.ModelPath)}'.{backupInfo}", isWarning: false);

            if (_generateAfterSave)
            {
                _generateAfterSave = false;
                ProceedWithGeneration();
            }
        }
        catch (Exception ex)
        {
            _generateAfterSave = false;
            SetStatus($"No se pudo guardar: {ex.Message}", isWarning: true);
            GD.PushError($"[ModelEditor] Error saving model as '{path}': {ex}");
        }
    }

    private void OnAutoLayoutButtonPressed()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        var measuredSizes = CollectMeasuredGraphNodeSizes();
        _editingService.RecomputeAutoLayout(measuredSizes);
        SetStatus("Cajas reorganizadas automáticamente sin solapamientos.", isWarning: false);
    }

    private void OnValidateButtonPressed()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        var report = _generationService.Validate(_editingService.Document!, _activeGenConfig?.GenModel);
        _generationPanel.RenderValidationReport(report, _activeGenConfig);

        if (report.HasErrors)
        {
            SetStatus($"Validación: {report.ErrorCount} error(es). Haz clic en un error abajo para ir al elemento.", isWarning: true);
        }
        else if (report.WarningCount > 0)
        {
            SetStatus($"Validación correcta con {report.WarningCount} aviso(s).", isWarning: false);
        }
        else
        {
            SetStatus("Validación correcta: 0 errores y 0 avisos.", isWarning: false);
        }
    }

    private void OnGenerateButtonPressed()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        // For an unsaved new model, ask where to save the model first, then ask once where to generate.
        if (string.IsNullOrWhiteSpace(_editingService.ModelPath))
        {
            _generateAfterSave = true;
            SetStatus("Guarda primero el modelo para poder elegir la carpeta donde generar el código.", isWarning: true);
            OpenSaveAsDialog();
            return;
        }

        ProceedWithGeneration();
    }

    private void ProceedWithGeneration()
    {
        if (_activeGenConfig is null)
        {
            OpenGenerateConfigDialog(runGenerationOnConfirm: true);
            return;
        }

        RunInProcessGeneration(_activeGenConfig);
    }

    private void OnDestinationButtonPressed()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_editingService.ModelPath))
        {
            _generateAfterSave = false;
            SetStatus("Guarda primero el modelo antes de configurar la carpeta de generación.", isWarning: true);
            OpenSaveAsDialog();
            return;
        }

        OpenGenerateConfigDialog(runGenerationOnConfirm: false);
    }

    private void OpenGenerateConfigDialog(bool runGenerationOnConfirm)
    {
        _generateAfterConfig = runGenerationOnConfirm;
        _generateConfigDialog.OkButtonText = runGenerationOnConfirm ? "Generar en esta carpeta" : "Guardar destino";

        RefreshGenerationConfigsForCurrentModel();

        _existingProfileOption.Clear();
        bool hasExisting = _discoveredConfigs.Count > 0;
        _existingConfigRow.Visible = hasExisting;

        if (hasExisting)
        {
            int selectedIdx = 0;
            for (int i = 0; i < _discoveredConfigs.Count; i++)
            {
                _existingProfileOption.AddItem(_discoveredConfigs[i].DisplayLabel);
                if (_activeGenConfig is not null &&
                    string.Equals(_discoveredConfigs[i].GenModelPath, _activeGenConfig.GenModelPath, StringComparison.Ordinal))
                {
                    selectedIdx = i;
                }
            }

            _existingProfileOption.AddItem("Crear o cambiar carpeta y tipo…");
            _existingProfileOption.Selected = selectedIdx;
        }

        string defaultFolder = _activeGenConfig?.ResolvedOutputDirectory
            ?? EditorGenerationService.GetDefaultOutputDirectory(_editingService.ModelPath!);
        _folderLineEdit.Text = defaultFolder;

        var defaultTarget = _activeGenConfig?.GenModel.Target ?? GenerationTarget.MinimalOop;
        _targetOption.Selected = defaultTarget == GenerationTarget.FrifloEcs ? 1 : 0;

        UpdateGenerateConfigDialogState();
        _generateConfigDialog.PopupCentered();
    }

    private void UpdateGenerateConfigDialogState()
    {
        bool useExisting = _existingConfigRow.Visible &&
            _existingProfileOption.Selected >= 0 &&
            _existingProfileOption.Selected < _discoveredConfigs.Count;

        _customConfigSection.Visible = !useExisting;

        if (useExisting)
        {
            var entry = _discoveredConfigs[_existingProfileOption.Selected];
            string targetName = EditorGenerationService.FormatTargetFriendlyName(entry.GenModel.Target);
            _previewOutputLabel.Text =
                $"El código ({targetName}) se escribirá en:\n{entry.ResolvedOutputDirectory}";
        }
        else
        {
            var target = _targetOption.Selected == 1 ? GenerationTarget.FrifloEcs : GenerationTarget.MinimalOop;
            _targetDescLabel.Text = EditorGenerationService.FormatTargetDescription(target);

            string folder = string.IsNullOrWhiteSpace(_folderLineEdit.Text)
                ? "(elige una carpeta)"
                : Path.GetFullPath(_folderLineEdit.Text.Trim());
            _previewOutputLabel.Text =
                $"Se guardará esta preferencia una sola vez y el código se escribirá en:\n{folder}";
        }
    }

    private void OnBrowseOutputFolderPressed()
    {
        string current = _folderLineEdit.Text.Trim();
        if (!string.IsNullOrWhiteSpace(current) && Directory.Exists(current))
        {
            _outputDirDialog.CurrentDir = current;
        }
        else if (!string.IsNullOrWhiteSpace(_editingService.ModelPath))
        {
            _outputDirDialog.CurrentDir = Path.GetDirectoryName(_editingService.ModelPath) ?? ProjectSettings.GlobalizePath("res://");
        }

        _outputDirDialog.PopupCentered();
    }

    private void OnOutputDirSelected(string dir)
    {
        _folderLineEdit.Text = Path.GetFullPath(dir);
        UpdateGenerateConfigDialogState();
    }

    private void OnGenerateConfigConfirmed()
    {
        if (!_editingService.IsLoaded || string.IsNullOrWhiteSpace(_editingService.ModelPath))
        {
            return;
        }

        try
        {
            bool useExisting = _existingConfigRow.Visible &&
                _existingProfileOption.Selected >= 0 &&
                _existingProfileOption.Selected < _discoveredConfigs.Count;

            if (useExisting)
            {
                _activeGenConfig = _discoveredConfigs[_existingProfileOption.Selected];
            }
            else
            {
                string chosenFolder = _folderLineEdit.Text.Trim();
                if (string.IsNullOrWhiteSpace(chosenFolder))
                {
                    SetStatus("Debes elegir una carpeta de salida para generar el código.", isWarning: true);
                    return;
                }

                var chosenTarget = _targetOption.Selected == 1
                    ? GenerationTarget.FrifloEcs
                    : GenerationTarget.MinimalOop;

                _activeGenConfig = _generationService.CreateAndSaveGenModel(
                    _editingService.ModelPath,
                    chosenFolder,
                    chosenTarget,
                    _editingService.Document?.Package.Name);

                RefreshGenerationConfigsForCurrentModel(preferPath: _activeGenConfig.GenModelPath);
            }

            RememberGenModelForCurrentModel(_activeGenConfig);
            UpdateHeaderState();
            _generationPanel.UpdateConfiguredDestination(_activeGenConfig);

            if (_generateAfterConfig)
            {
                _generateAfterConfig = false;
                RunInProcessGeneration(_activeGenConfig);
            }
            else
            {
                SetStatus($"Destino guardado: {_activeGenConfig.ResolvedOutputDirectory}", isWarning: false);
            }
        }
        catch (Exception ex)
        {
            SetStatus($"No se pudo guardar la configuración de generación: {ex.Message}", isWarning: true);
            GD.PushError($"[ModelEditor] Error configuring generation: {ex}");
        }
    }

    private void RunInProcessGeneration(GenerationConfigEntry config)
    {
        try
        {
            var report = _generationService.GenerateInProcess(
                _editingService.Document!,
                config.GenModel,
                config.GenModelPath);

            _generationPanel.RenderGenerationReport(report);

            if (!report.Succeeded)
            {
                SetStatus(
                    $"No se generó código: hay {report.Validation.ErrorCount} error(es). Haz clic en cada error abajo para ir al elemento.",
                    isWarning: true);
                return;
            }

            SetStatus(
                $"Código generado en {report.OutputDirectory} (creados: {report.CreatedCount}, cambiados: {report.ModifiedCount}, borrados: {report.DeletedCount}).",
                isWarning: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Error al generar código: {ex.Message}", isWarning: true);
            GD.PushError($"[ModelEditor] Error during in-process generation: {ex}");
        }
    }

    private void RefreshGenerationConfigsForCurrentModel(string? preferPath = null)
    {
        if (string.IsNullOrWhiteSpace(_editingService.ModelPath))
        {
            _discoveredConfigs = [];
            _activeGenConfig = null;
            return;
        }

        string fullModelPath = Path.GetFullPath(_editingService.ModelPath);
        _discoveredConfigs = _generationService.DiscoverGenModelsForModel(fullModelPath).ToList();

        string? preferredGenModelPath = preferPath;
        if (string.IsNullOrWhiteSpace(preferredGenModelPath) &&
            _preferences.LastGenModelByModelPath is not null &&
            _preferences.LastGenModelByModelPath.TryGetValue(fullModelPath, out var savedGenPath) &&
            File.Exists(savedGenPath))
        {
            preferredGenModelPath = Path.GetFullPath(savedGenPath);
        }

        if (!string.IsNullOrWhiteSpace(preferredGenModelPath))
        {
            var match = _discoveredConfigs.FirstOrDefault(c =>
                string.Equals(c.GenModelPath, preferredGenModelPath, StringComparison.Ordinal));
            if (match is not null)
            {
                _activeGenConfig = match;
                return;
            }

            if (File.Exists(preferredGenModelPath))
            {
                try
                {
                    var loaded = _generationService.LoadGenModelEntry(preferredGenModelPath);
                    _discoveredConfigs.Insert(0, loaded);
                    _activeGenConfig = loaded;
                    return;
                }
                catch
                {
                    // Fall back to discovered configs.
                }
            }
        }

        _activeGenConfig = _discoveredConfigs.FirstOrDefault();
    }

    private void RememberGenModelForCurrentModel(GenerationConfigEntry config)
    {
        if (string.IsNullOrWhiteSpace(_editingService.ModelPath))
        {
            return;
        }

        _preferences.LastGenModelByModelPath ??= new Dictionary<string, string>(StringComparer.Ordinal);
        _preferences.LastGenModelByModelPath[Path.GetFullPath(_editingService.ModelPath)] = config.GenModelPath;
        SavePreferencesSafe();
    }

    private void NavigateToDiagnostic(DiagnosticNavigationTarget target)
    {
        if (string.IsNullOrWhiteSpace(target.ClassId))
        {
            SetStatus($"{target.DisplayLocation}: {target.Diagnostic.Message}", isWarning: true);
            return;
        }

        _highlightedMemberId = target.MemberId;
        SelectClass(target.ClassId, target.MemberId);
        CenterGraphOnClass(target.ClassId);
        SetStatus($"Mostrando {target.DisplayLocation}: {target.Diagnostic.Message}", isWarning: false);
    }

    private void CenterGraphOnClass(string classId)
    {
        if (!_graphNodesByClassId.TryGetValue(classId, out var graphNode) ||
            !GodotObject.IsInstanceValid(graphNode))
        {
            return;
        }

        Vector2 nodeCenter = graphNode.PositionOffset + (graphNode.Size * 0.5f);
        _graphEdit.ScrollOffset = (nodeCenter * _graphEdit.Zoom) - (_graphEdit.Size * 0.5f);
    }

    private void OpenFolderInFileManager(string folderPath)
    {
        if (!Directory.Exists(folderPath))
        {
            SetStatus($"La carpeta aún no existe: {folderPath}", isWarning: true);
            return;
        }

        var err = OS.ShellOpen(folderPath);
        if (err != Error.Ok)
        {
            SetStatus($"No se pudo abrir el explorador de archivos ({err}). Ruta: {folderPath}", isWarning: true);
        }
    }

    private void OnToggleFirstStepsPressed()
    {
        _preferences.HideFirstStepsGuide = !_preferences.HideFirstStepsGuide;
        SavePreferencesSafe();
        UpdateWorkspaceVisibility();
        RefreshFirstSteps();
    }

    private void OnHideFirstStepsPressed()
    {
        _preferences.HideFirstStepsGuide = true;
        SavePreferencesSafe();
        UpdateWorkspaceVisibility();
    }

    private void OnHelpButtonPressed()
    {
        _helpDialog.PopupCentered();
    }

    private void OnOpenFileSelected(string path)
    {
        OpenModelFile(path);
    }

    private void RequestDeleteConfirmation(string message, Action onConfirmed)
    {
        _pendingDeleteAction = onConfirmed;
        _confirmDeleteDialog.DialogText = message;
        _confirmDeleteDialog.PopupCentered();
    }

    private void OnDeleteConfirmed()
    {
        var action = _pendingDeleteAction;
        _pendingDeleteAction = null;
        action?.Invoke();
    }

    private void OnGraphNodeSelected(Node node)
    {
        if (_isRendering)
        {
            return;
        }

        if (_classIdByNodeName.TryGetValue(node.Name, out var classId))
        {
            _selectedClassId = classId;
            _highlightedMemberId = null;
            ApplySelectionHighlight();
            _inspector.Render(_selectedClassId);
        }
    }

    private void OnGraphNodeDeselected(Node node)
    {
        if (_isRendering)
        {
            return;
        }

        if (_classIdByNodeName.TryGetValue(node.Name, out var classId) &&
            string.Equals(_selectedClassId, classId, StringComparison.Ordinal))
        {
            _selectedClassId = null;
            _highlightedMemberId = null;
            ApplySelectionHighlight();
            _inspector.Render(null);
        }
    }

    private void OnModelChanged()
    {
        UpdateWorkspaceVisibility();
        if (!_editingService.IsLoaded)
        {
            return;
        }

        if (_selectedClassId is not null && _editingService.GetClass(_selectedClassId) is null)
        {
            _selectedClassId = null;
            _highlightedMemberId = null;
        }

        RenderDiagram();
        UpdateHeaderState();
        RefreshFirstSteps();
        _inspector.Render(_selectedClassId, _highlightedMemberId);
    }

    private void OnDirtyStateChanged()
    {
        UpdateHeaderState();
        RefreshFirstSteps();
    }

    private void RefreshFirstSteps()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        var state = FirstStepsTracker.Evaluate(_editingService);
        _generationPanel.RenderFirstSteps(state);
    }

    private void UpdateWorkspaceVisibility()
    {
        bool loaded = _editingService.IsLoaded;
        _welcomeOverlay.Visible = !loaded;
        _workspaceSplit.Visible = loaded;
        _firstStepsPanel.Visible = loaded && !_preferences.HideFirstStepsGuide;
        _emptyCanvasHint.Visible = loaded && (_editingService.Document?.Package.Classes.Count ?? 0) == 0;
    }

    private void UpdateHeaderState()
    {
        bool loaded = _editingService.IsLoaded;
        _addClassButton.Disabled = !loaded;
        _saveButton.Disabled = !loaded;
        _autoLayoutButton.Disabled = !loaded;
        _validateButton.Disabled = !loaded;
        _generateButton.Disabled = !loaded;
        _destinationButton.Disabled = !loaded;
        _firstStepsToggleButton.Disabled = !loaded;

        string dirtySuffix = _editingService.IsDirty ? " *" : string.Empty;
        _saveButton.Text = _editingService.IsDirty ? "Guardar *" : "Guardar";

        if (!loaded)
        {
            _destinationButton.Text = "Destino…";
            _generateButton.TooltipText = EditorCopy.TooltipGenerate;
            _destinationButton.TooltipText = EditorCopy.TooltipDestination;
        }
        else if (_activeGenConfig is not null)
        {
            string folderName = Path.GetFileName(
                _activeGenConfig.ResolvedOutputDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            _destinationButton.Text = $"Destino: {(string.IsNullOrWhiteSpace(folderName) ? "carpeta" : folderName)}";
            string targetName = EditorGenerationService.FormatTargetFriendlyName(_activeGenConfig.GenModel.Target);
            string fullInfo = $"Validará el modelo y escribirá código ({targetName}) en:\n{_activeGenConfig.ResolvedOutputDirectory}";
            _generateButton.TooltipText = fullInfo;
            _destinationButton.TooltipText = $"Cambiar carpeta o tipo de código.\nDestino actual ({targetName}):\n{_activeGenConfig.ResolvedOutputDirectory}";
        }
        else
        {
            _destinationButton.Text = "Elegir destino…";
            _generateButton.TooltipText =
                "Aún no has elegido carpeta de salida. Al pulsar Generar, te preguntará una sola vez en qué carpeta escribir el código y qué tipo prefieres.";
            _destinationButton.TooltipText = EditorCopy.TooltipDestination;
        }

        string pathText = !loaded
            ? "Ningún modelo abierto"
            : string.IsNullOrWhiteSpace(_editingService.ModelPath)
                ? $"Modelo nuevo (sin guardar){dirtySuffix}"
                : $"{_editingService.ModelPath}{dirtySuffix}";

        _pathLabel.Text = pathText;
        _pathLabel.TooltipText = pathText;
    }

    private void SetStatus(string message, bool isWarning)
    {
        _statusLabel.Text = message;
        _statusLabel.TooltipText = message;
        _statusLabel.AddThemeColorOverride("font_color", isWarning ? StatusWarningColor : StatusNormalColor);
    }

    private void SelectClass(string? classId, string? highlightedMemberId = null)
    {
        _selectedClassId = classId;
        _highlightedMemberId = highlightedMemberId;
        _isRendering = true;
        try
        {
            foreach (var (id, graphNode) in _graphNodesByClassId)
            {
                if (GodotObject.IsInstanceValid(graphNode))
                {
                    graphNode.Selected = string.Equals(id, _selectedClassId, StringComparison.Ordinal);
                }
            }
        }
        finally
        {
            _isRendering = false;
        }

        ApplySelectionHighlight();
        _inspector.Render(_selectedClassId, _highlightedMemberId);
    }

    private Dictionary<string, NodeSize> CollectMeasuredGraphNodeSizes()
    {
        var sizes = new Dictionary<string, NodeSize>(StringComparer.Ordinal);
        foreach (var (classId, graphNode) in _graphNodesByClassId)
        {
            if (GodotObject.IsInstanceValid(graphNode) && graphNode.Size.X > 1f && graphNode.Size.Y > 1f)
            {
                sizes[classId] = new NodeSize(graphNode.Size.X, graphNode.Size.Y);
            }
        }

        return sizes;
    }

    private void RenderDiagram()
    {
        _isRendering = true;
        try
        {
            var snapshot = _editingService.BuildDiagramProjection();
            _lastSnapshot = snapshot;
            ClearGraphNodes();

            foreach (var nodeView in snapshot.Nodes)
            {
                var graphNode = BuildGraphNode(nodeView);
                _graphEdit.AddChild(graphNode);

                _nodeNamesByClassId[nodeView.ClassId] = graphNode.Name;
                _classIdByNodeName[graphNode.Name] = nodeView.ClassId;
                _graphNodesByClassId[nodeView.ClassId] = graphNode;

                if (string.Equals(nodeView.ClassId, _selectedClassId, StringComparison.Ordinal))
                {
                    graphNode.Selected = true;
                }
            }

            foreach (var edge in snapshot.Edges)
            {
                if (_nodeNamesByClassId.TryGetValue(edge.FromClassId, out var fromName) &&
                    _nodeNamesByClassId.TryGetValue(edge.ToClassId, out var toName))
                {
                    _graphEdit.ConnectNode(fromName, edge.FromPort, toName, edge.ToPort);
                }
            }

            _emptyCanvasHint.Visible = snapshot.Nodes.Count == 0;
            ApplySelectionHighlight();
        }
        finally
        {
            _isRendering = false;
        }
    }

    private void ApplySelectionHighlight()
    {
        if (_lastSnapshot is null)
        {
            return;
        }

        var highlight = DiagramHighlighter.Compute(_lastSnapshot, _selectedClassId);

        foreach (var edge in _lastSnapshot.Edges)
        {
            if (_nodeNamesByClassId.TryGetValue(edge.FromClassId, out var fromName) &&
                _nodeNamesByClassId.TryGetValue(edge.ToClassId, out var toName))
            {
                float activity = highlight.IsEdgeDimmed(edge.Id) ? DimmedConnectionActivityAmount : 0.0f;
                _graphEdit.SetConnectionActivity(fromName, edge.FromPort, toName, edge.ToPort, activity);
            }
        }

        foreach (var nodeView in _lastSnapshot.Nodes)
        {
            if (!_graphNodesByClassId.TryGetValue(nodeView.ClassId, out var graphNode) ||
                !GodotObject.IsInstanceValid(graphNode))
            {
                continue;
            }

            bool isSelected = highlight.HasSelection &&
                string.Equals(nodeView.ClassId, highlight.SelectedClassId, StringComparison.Ordinal);

            foreach (var row in nodeView.Rows)
            {
                if (row.HasLeftPort && row.LeftPortKind.HasValue)
                {
                    Color color = GetPortColor(row.LeftPortKind.Value);
                    graphNode.SetSlotColorLeft(row.SlotIndex, isSelected ? color.Lightened(0.22f) : color);
                }

                if (row.HasRightPort && row.RightPortKind.HasValue)
                {
                    Color color = GetPortColor(row.RightPortKind.Value);
                    graphNode.SetSlotColorRight(row.SlotIndex, isSelected ? color.Lightened(0.22f) : color);
                }
            }
        }
    }

    private void ClearGraphNodes()
    {
        _graphEdit.ClearConnections();
        _classIdByNodeName.Clear();
        _nodeNamesByClassId.Clear();
        _graphNodesByClassId.Clear();

        var toRemove = new List<GraphNode>();
        foreach (Node child in _graphEdit.GetChildren())
        {
            if (child is GraphNode graphNode)
            {
                toRemove.Add(graphNode);
            }
        }

        foreach (var graphNode in toRemove)
        {
            _graphEdit.RemoveChild(graphNode);
            graphNode.QueueFree();
        }
    }

    private GraphNode BuildGraphNode(DiagramNodeView nodeView)
    {
        var graphNode = new GraphNode
        {
            Name = SanitizeNodeName(nodeView.ClassId),
            Title = nodeView.DisplayTitle,
            PositionOffset = new Vector2(nodeView.Position.X, nodeView.Position.Y),
            Resizable = false,
            Draggable = true,
            CustomMinimumSize = new Vector2(270f, 0f)
        };

        ApplyTitlebarStyle(graphNode, nodeView);

        string capturedClassId = nodeView.ClassId;
        graphNode.PositionOffsetChanged += () =>
        {
            if (_isRendering || !_editingService.IsLoaded)
            {
                return;
            }

            _editingService.SetClassPosition(capturedClassId, graphNode.PositionOffset.X, graphNode.PositionOffset.Y);
        };

        foreach (var row in nodeView.Rows)
        {
            var label = new Label
            {
                Text = row.Label,
                MouseFilter = MouseFilterEnum.Ignore
            };
            label.AddThemeColorOverride("font_color", GetRowTextColor(row));
            graphNode.AddChild(label);

            int leftType = row.LeftPortKind.HasValue ? (int)row.LeftPortKind.Value : 0;
            Color leftColor = row.LeftPortKind.HasValue ? GetPortColor(row.LeftPortKind.Value) : Colors.White;
            int rightType = row.RightPortKind.HasValue ? (int)row.RightPortKind.Value : 0;
            Color rightColor = row.RightPortKind.HasValue ? GetPortColor(row.RightPortKind.Value) : Colors.White;

            graphNode.SetSlot(
                row.SlotIndex,
                row.HasLeftPort,
                leftType,
                leftColor,
                row.HasRightPort,
                rightType,
                rightColor);
        }

        return graphNode;
    }

    private static void ApplyTitlebarStyle(GraphNode graphNode, DiagramNodeView nodeView)
    {
        Color baseColor = nodeView.IsMarker
            ? TitlebarMarkerColor
            : nodeView.IsAbstract
                ? TitlebarAbstractColor
                : TitlebarConcreteColor;

        graphNode.AddThemeStyleboxOverride("titlebar", CreateTitlebarStyleBox(baseColor));
        graphNode.AddThemeStyleboxOverride("titlebar_selected", CreateTitlebarStyleBox(baseColor.Lightened(0.18f)));
    }

    private static StyleBoxFlat CreateTitlebarStyleBox(Color bgColor)
    {
        return new StyleBoxFlat
        {
            BgColor = bgColor,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            ContentMarginLeft = 10f,
            ContentMarginRight = 10f,
            ContentMarginTop = 6f,
            ContentMarginBottom = 6f
        };
    }

    private static Color GetPortColor(DiagramPortKind kind) => kind switch
    {
        DiagramPortKind.Inheritance => InheritanceColor,
        DiagramPortKind.Reference => ReferenceColor,
        DiagramPortKind.ContainmentReference => ContainmentColor,
        DiagramPortKind.DerivedReference => DerivedReferenceColor,
        DiagramPortKind.MarkerAppliesTo => MarkerColor,
        _ => Colors.White
    };

    private static Color GetRowTextColor(DiagramNodeRow row) => row.Kind switch
    {
        DiagramRowKind.InheritanceHeader => InheritanceColor.Lightened(0.25f),
        DiagramRowKind.ReferenceTargetHeader => MutedTextColor,
        DiagramRowKind.Attribute => AttributeTextColor,
        DiagramRowKind.ValueRelation => ValueRelationTextColor,
        DiagramRowKind.Reference => row.RightPortKind.HasValue
            ? GetPortColor(row.RightPortKind.Value).Lightened(0.18f)
            : ReferenceColor,
        DiagramRowKind.MarkerTarget => MarkerColor.Lightened(0.22f),
        DiagramRowKind.EmptyHint => MutedTextColor,
        _ => AttributeTextColor
    };

    private static string SanitizeNodeName(string classId)
    {
        Span<char> buffer = stackalloc char[classId.Length];
        for (int i = 0; i < classId.Length; i++)
        {
            char c = classId[i];
            buffer[i] = char.IsLetterOrDigit(c) || c == '_' ? c : '_';
        }

        return buffer.Length == 0 ? "cls_node" : new string(buffer);
    }
}
