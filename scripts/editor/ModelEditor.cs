#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using Godot;
using Modeling.Edit;
using Modeling.Edit.Diagram;
using Modeling.Edit.Layout;

namespace Game.Editor;

/// <summary>
/// Visual model editor scene controller (Stages A + B) over ModelEditingService.
/// Keeps all modeling/layout/projection/save logic in Modeling.Edit (pure C#, no Godot, no ECS).
/// </summary>
public partial class ModelEditor : Control
{
    private static readonly Color InheritanceColor = new(0.30f, 0.64f, 1.00f);
    private static readonly Color ReferenceColor = new(0.35f, 0.85f, 0.50f);
    private static readonly Color ContainmentColor = new(1.00f, 0.72f, 0.30f);
    private static readonly Color DerivedReferenceColor = new(0.62f, 0.72f, 0.84f);
    private static readonly Color MarkerColor = new(0.78f, 0.49f, 1.00f);

    private static readonly Color TitlebarConcreteColor = new(0.18f, 0.36f, 0.31f);
    private static readonly Color TitlebarAbstractColor = new(0.20f, 0.38f, 0.58f);
    private static readonly Color TitlebarMarkerColor = new(0.42f, 0.25f, 0.56f);

    private static readonly Color AttributeTextColor = new(0.92f, 0.94f, 0.96f);
    private static readonly Color ValueRelationTextColor = new(0.68f, 0.90f, 0.95f);
    private static readonly Color MutedTextColor = new(0.68f, 0.71f, 0.76f);

    private static readonly Color StatusNormalColor = new(0.90f, 0.93f, 0.96f);
    private static readonly Color StatusWarningColor = new(1.00f, 0.82f, 0.36f);

    private readonly ModelEditingService _editingService = new();
    private readonly Dictionary<StringName, string> _classIdByNodeName = new();
    private readonly Dictionary<string, GraphNode> _graphNodesByClassId = new(StringComparer.Ordinal);

    private Button _openButton = null!;
    private Button _addClassButton = null!;
    private Button _saveButton = null!;
    private Button _autoLayoutButton = null!;
    private Label _pathLabel = null!;
    private Label _statusLabel = null!;
    private GraphEdit _graphEdit = null!;
    private VBoxContainer _inspectorContent = null!;
    private FileDialog _openFileDialog = null!;
    private ConfirmationDialog _confirmDeleteDialog = null!;

    private ClassInspectorView _inspector = null!;
    private string? _selectedClassId;
    private Action? _pendingDeleteAction;
    private bool _isRendering;

    public override void _Ready()
    {
        _openButton = GetNode<Button>("RootLayout/TopBarPanel/TopBar/OpenButton");
        _addClassButton = GetNode<Button>("RootLayout/TopBarPanel/TopBar/AddClassButton");
        _saveButton = GetNode<Button>("RootLayout/TopBarPanel/TopBar/SaveButton");
        _autoLayoutButton = GetNode<Button>("RootLayout/TopBarPanel/TopBar/AutoLayoutButton");
        _pathLabel = GetNode<Label>("RootLayout/TopBarPanel/TopBar/PathLabel");
        _statusLabel = GetNode<Label>("RootLayout/StatusBarPanel/StatusLabel");
        _graphEdit = GetNode<GraphEdit>("RootLayout/MainSplit/GraphEdit");
        _inspectorContent = GetNode<VBoxContainer>("RootLayout/MainSplit/InspectorPanel/InspectorScroll/InspectorContent");
        _openFileDialog = GetNode<FileDialog>("OpenFileDialog");
        _confirmDeleteDialog = GetNode<ConfirmationDialog>("ConfirmDeleteDialog");

        _inspector = new ClassInspectorView(
            _inspectorContent,
            _editingService,
            SetStatus,
            RequestDeleteConfirmation);

        ConfigureGraphEdit();
        ConfigureDialogs();

        _openButton.Pressed += OnOpenButtonPressed;
        _addClassButton.Pressed += OnAddClassButtonPressed;
        _saveButton.Pressed += OnSaveButtonPressed;
        _autoLayoutButton.Pressed += OnAutoLayoutButtonPressed;
        _openFileDialog.FileSelected += OnFileSelected;
        _confirmDeleteDialog.Confirmed += OnDeleteConfirmed;
        _graphEdit.NodeSelected += OnGraphNodeSelected;
        _graphEdit.NodeDeselected += OnGraphNodeDeselected;

        _editingService.Changed += OnModelChanged;
        _editingService.DirtyStateChanged += UpdateHeaderState;

        UpdateHeaderState();
        _inspector.Render(null);
        TryLoadFromCommandLineArgs();
    }

    public override void _ExitTree()
    {
        _editingService.Changed -= OnModelChanged;
        _editingService.DirtyStateChanged -= UpdateHeaderState;
    }

    public void OpenModelFile(string path)
    {
        try
        {
            _selectedClassId = null;
            _editingService.LoadFromFile(path);
            var snapshot = _editingService.BuildDiagramProjection();
            SetStatus(
                $"Modelo '{snapshot.PackageName}' cargado: {snapshot.Nodes.Count} clases, {snapshot.Edges.Count} conexiones.",
                isWarning: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Error al abrir '{path}': {ex.Message}", isWarning: true);
            GD.PushError($"[ModelEditor] Error loading model '{path}': {ex}");
        }
    }

    private void ConfigureGraphEdit()
    {
        _graphEdit.RightDisconnects = false;
        _graphEdit.SnappingEnabled = true;
        _graphEdit.SnappingDistance = 20;
        _graphEdit.ShowGrid = true;
        _graphEdit.MinimapEnabled = true;
        _graphEdit.ConnectionLinesThickness = 3.0f;
    }

    private void ConfigureDialogs()
    {
        _openFileDialog.FileMode = FileDialog.FileModeEnum.OpenFile;
        _openFileDialog.Access = FileDialog.AccessEnum.Filesystem;
        _openFileDialog.Filters = ["*.model.json ; Modelos de dominio (*.model.json)"];

        string samplesDir = ProjectSettings.GlobalizePath("res://samples");
        _openFileDialog.CurrentDir = Directory.Exists(samplesDir)
            ? samplesDir
            : ProjectSettings.GlobalizePath("res://");

        _confirmDeleteDialog.OkButtonText = "Borrar";
        _confirmDeleteDialog.CancelButtonText = "Cancelar";
    }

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

    private void OnOpenButtonPressed()
    {
        _openFileDialog.PopupCentered();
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
            SetStatus("Clase nueva añadida con ID y clave automáticos.", isWarning: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Error al añadir clase: {ex.Message}", isWarning: true);
        }
    }

    private void OnSaveButtonPressed()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        try
        {
            var saveResult = _editingService.Save();
            string backupInfo = saveResult.ModelBackupPath is not null
                ? " (copia .bak conservada)"
                : string.Empty;
            SetStatus(
                $"Guardado: {Path.GetFileName(saveResult.ModelPath)} y {Path.GetFileName(saveResult.LayoutPath)}{backupInfo}.",
                isWarning: false);
        }
        catch (Exception ex)
        {
            SetStatus($"Error al guardar: {ex.Message}", isWarning: true);
            GD.PushError($"[ModelEditor] Error saving model: {ex}");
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
        SetStatus("Diseño reorganizado por niveles de herencia sin solapamientos.", isWarning: false);
    }

    private void OnFileSelected(string path)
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
            _inspector.Render(null);
        }
    }

    private void OnModelChanged()
    {
        if (!_editingService.IsLoaded)
        {
            return;
        }

        if (_selectedClassId is not null && _editingService.GetClass(_selectedClassId) is null)
        {
            _selectedClassId = null;
        }

        RenderDiagram();
        UpdateHeaderState();
        _inspector.Render(_selectedClassId);
    }

    private void UpdateHeaderState()
    {
        bool loaded = _editingService.IsLoaded;
        _addClassButton.Disabled = !loaded;
        _saveButton.Disabled = !loaded;
        _autoLayoutButton.Disabled = !loaded;

        string dirtySuffix = _editingService.IsDirty ? " *" : string.Empty;
        _saveButton.Text = _editingService.IsDirty ? "Guardar *" : "Guardar";
        _pathLabel.Text = loaded
            ? $"{_editingService.ModelPath ?? "(sin archivo)"}{dirtySuffix}"
            : "Ningún modelo abierto";
    }

    private void SetStatus(string message, bool isWarning)
    {
        _statusLabel.Text = message;
        _statusLabel.AddThemeColorOverride("font_color", isWarning ? StatusWarningColor : StatusNormalColor);
    }

    private void SelectClass(string? classId)
    {
        _selectedClassId = classId;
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

        _inspector.Render(_selectedClassId);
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
            ClearGraphNodes();

            var nodeNamesByClassId = new Dictionary<string, StringName>(StringComparer.Ordinal);
            foreach (var nodeView in snapshot.Nodes)
            {
                var graphNode = BuildGraphNode(nodeView);
                _graphEdit.AddChild(graphNode);

                nodeNamesByClassId[nodeView.ClassId] = graphNode.Name;
                _classIdByNodeName[graphNode.Name] = nodeView.ClassId;
                _graphNodesByClassId[nodeView.ClassId] = graphNode;

                if (string.Equals(nodeView.ClassId, _selectedClassId, StringComparison.Ordinal))
                {
                    graphNode.Selected = true;
                }
            }

            foreach (var edge in snapshot.Edges)
            {
                if (nodeNamesByClassId.TryGetValue(edge.FromClassId, out var fromName) &&
                    nodeNamesByClassId.TryGetValue(edge.ToClassId, out var toName))
                {
                    _graphEdit.ConnectNode(fromName, edge.FromPort, toName, edge.ToPort);
                }
            }
        }
        finally
        {
            _isRendering = false;
        }
    }

    private void ClearGraphNodes()
    {
        _graphEdit.ClearConnections();
        _classIdByNodeName.Clear();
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
            // Remove synchronously before QueueFree so reused node names do not collide in the same frame.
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
