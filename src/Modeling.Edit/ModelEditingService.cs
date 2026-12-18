using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Edit.Diagram;
using Modeling.Edit.Editing;
using Modeling.Edit.Layout;

namespace Modeling.Edit;

/// <summary>
/// Single entry point for model and diagram-layout session state and edits.
/// Keeping all mutations in this service allows introducing ICommand/CompoundCommand
/// Undo/Redo later without rewriting the Godot UI layer.
/// </summary>
public sealed class ModelEditingService
{
    public ModelDocument? Document { get; private set; }

    public DiagramLayout? Layout { get; private set; }

    public string? ModelPath { get; private set; }

    public string? LayoutPath { get; private set; }

    public bool IsLoaded => Document is not null && Layout is not null;

    public bool IsDirty { get; private set; }

    public string? LastWarning { get; private set; }

    /// <summary>
    /// Raised when the model structure or full diagram layout changes and the view should re-render.
    /// </summary>
    public event Action? Changed;

    /// <summary>
    /// Raised when dirty/save/position state changes without requiring full GraphNode reconstruction.
    /// </summary>
    public event Action? DirtyStateChanged;

    public void CreateNew(string packageName = "MiModelo")
    {
        string finalName = string.IsNullOrWhiteSpace(packageName) ? "MiModelo" : packageName.Trim();
        string pkgSlug = ModelDefaults.ToSnakeCase(finalName);
        if (string.IsNullOrEmpty(pkgSlug))
        {
            pkgSlug = "mi_modelo";
        }

        var document = new ModelDocument
        {
            SchemaVersion = ModelDocument.CurrentSchemaVersion,
            Package = new ModelPackage
            {
                Id = $"pkg_{pkgSlug}",
                Name = finalName,
                DataTypes =
                [
                    new DataTypeDefinition { Id = "dt_string", Name = "String", PrimitiveKind = PrimitiveKind.String },
                    new DataTypeDefinition { Id = "dt_int32", Name = "Int32", PrimitiveKind = PrimitiveKind.Int32 },
                    new DataTypeDefinition { Id = "dt_double", Name = "Double", PrimitiveKind = PrimitiveKind.Double },
                    new DataTypeDefinition { Id = "dt_bool", Name = "Boolean", PrimitiveKind = PrimitiveKind.Boolean }
                ]
            }
        };

        Document = document;
        Layout = new DiagramLayout();
        ModelPath = null;
        LayoutPath = null;
        IsDirty = true;
        LastWarning = null;

        NotifyChanged();
        NotifyDirtyStateChanged();
    }

    public void LoadFromFile(string modelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);

        string normalizedPath = EnsureModelExtension(modelPath);
        string fullModelPath = Path.GetFullPath(normalizedPath);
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
        document.Package ??= new ModelPackage();

        Document = document;
        Layout = AutoLayoutCalculator.EnsurePositions(document.Package, existingLayout);
        ModelPath = modelPath;
        LayoutPath = layoutPath ?? (string.IsNullOrWhiteSpace(modelPath)
            ? null
            : LayoutSerializer.GetDefaultLayoutPath(modelPath));
        IsDirty = false;
        LastWarning = null;

        NotifyChanged();
        NotifyDirtyStateChanged();
    }

    public void RecomputeAutoLayout(IReadOnlyDictionary<string, NodeSize>? measuredSizes = null)
    {
        EnsureLoaded();
        Layout = AutoLayoutCalculator.ComputeLayout(Package, measuredSizes);
        IsDirty = true;
        NotifyChanged();
        NotifyDirtyStateChanged();
    }

    public void SetClassPosition(string classId, float x, float y)
    {
        EnsureLoaded();
        ArgumentException.ThrowIfNullOrWhiteSpace(classId);

        if (Package.FindClass(classId) is null)
        {
            throw new InvalidOperationException($"No existe la clase '{classId}'.");
        }

        float rx = MathF.Round(x);
        float ry = MathF.Round(y);
        if (Layout!.Nodes.TryGetValue(classId, out var existing) &&
            MathF.Abs(existing.X - rx) < 0.01f &&
            MathF.Abs(existing.Y - ry) < 0.01f)
        {
            return;
        }

        Layout.Nodes[classId] = new NodePosition(rx, ry);
        IsDirty = true;
        NotifyDirtyStateChanged();
    }

    public EditResult AddClass(
        string? name = null,
        string? baseClassId = null,
        bool isAbstract = false,
        NodePosition? position = null)
    {
        EnsureLoaded();

        string finalName = string.IsNullOrWhiteSpace(name)
            ? ModelDefaults.GenerateUniqueClassName(Package, "NewClass")
            : name.Trim();

        if (!string.IsNullOrWhiteSpace(baseClassId))
        {
            var baseCls = RequireClass(baseClassId);
            if (baseCls.IsMarker)
            {
                throw new InvalidOperationException($"No se puede heredar de la clase marcadora '{baseCls.Name}'.");
            }
        }

        string classId = ModelDefaults.GenerateUniqueId(Package, "cls", finalName);
        var newClass = new ClassDefinition
        {
            Id = classId,
            Name = finalName,
            BaseClassId = string.IsNullOrWhiteSpace(baseClassId) ? null : baseClassId,
            IsAbstract = isAbstract,
            IsMarker = false,
            TagSerializationKey = isAbstract ? null : ModelDefaults.GenerateUniqueTagKey(Package, finalName)
        };

        Package.Classes.Add(newClass);
        Layout!.Nodes[classId] = position ?? ComputeNextFreePosition();

        IsDirty = true;
        LastWarning = null;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(classId);
    }

    public EditResult RenameClass(string classId, string newName)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        string trimmed = RequireNonEmptyName(newName, "la clase");

        if (string.Equals(cls.Name, trimmed, StringComparison.Ordinal))
        {
            return new EditResult(cls.Id);
        }

        string oldName = cls.Name;
        // Only change Name; keep Id and TagSerializationKey intact for saved-game/reference stability.
        cls.Name = trimmed;

        string warning = ModelDefaults.BuildManualRenameWarning("la clase", oldName, trimmed);
        IsDirty = true;
        LastWarning = warning;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(cls.Id, warning);
    }

    public EditResult SetClassBaseClass(string classId, string? baseClassId)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        if (cls.IsMarker)
        {
            throw new InvalidOperationException($"La clase marcadora '{cls.Name}' no puede tener clase base.");
        }

        string? normalizedBase = string.IsNullOrWhiteSpace(baseClassId) ? null : baseClassId;
        if (string.Equals(cls.BaseClassId, normalizedBase, StringComparison.Ordinal))
        {
            return new EditResult(cls.Id);
        }

        if (normalizedBase is not null)
        {
            if (string.Equals(normalizedBase, cls.Id, StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"La clase '{cls.Name}' no puede heredar de sí misma.");
            }

            var baseCls = RequireClass(normalizedBase);
            if (baseCls.IsMarker)
            {
                throw new InvalidOperationException($"No se puede heredar de la clase marcadora '{baseCls.Name}'.");
            }

            if (Package.IsSameOrSubclassOf(normalizedBase, cls.Id))
            {
                throw new InvalidOperationException(
                    $"Herencia cíclica no permitida: '{baseCls.Name}' ya deriva de '{cls.Name}'.");
            }
        }

        cls.BaseClassId = normalizedBase;
        IsDirty = true;
        LastWarning = null;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(cls.Id);
    }

    public EditResult SetClassAbstract(string classId, bool isAbstract)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        if (cls.IsMarker)
        {
            throw new InvalidOperationException($"La clase marcadora '{cls.Name}' no puede cambiarse a abstracta.");
        }

        if (cls.IsAbstract == isAbstract)
        {
            return new EditResult(cls.Id);
        }

        cls.IsAbstract = isAbstract;
        if (!isAbstract && string.IsNullOrWhiteSpace(cls.TagSerializationKey))
        {
            cls.TagSerializationKey = ModelDefaults.GenerateUniqueTagKey(Package, cls.Name);
        }

        IsDirty = true;
        LastWarning = null;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(cls.Id);
    }

    public DeleteImpact GetDeleteClassImpact(string classId)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);

        int subclasses = Package.Classes.Count(c =>
            !string.Equals(c.Id, classId, StringComparison.Ordinal) &&
            string.Equals(c.BaseClassId, classId, StringComparison.Ordinal));

        int incomingRefs = 0;
        foreach (var other in Package.Classes)
        {
            if (string.Equals(other.Id, classId, StringComparison.Ordinal))
            {
                continue;
            }

            incomingRefs += other.References.Count(r =>
                string.Equals(r.TargetClassId, classId, StringComparison.Ordinal));
        }

        int oppositeRefs = cls.References.Count(r => !string.IsNullOrWhiteSpace(r.OppositeReferenceId));

        return new DeleteImpact(cls.Name, "clase", subclasses, incomingRefs, oppositeRefs);
    }

    public EditResult DeleteClass(string classId)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        string deletedName = cls.Name;

        // Collect all reference IDs owned by the deleted class so opposites in other classes are cleaned up.
        var deletedRefIds = new HashSet<string>(cls.References.Select(r => r.Id), StringComparer.Ordinal);

        Package.Classes.Remove(cls);
        Layout!.Nodes.Remove(classId);

        foreach (var other in Package.Classes)
        {
            if (string.Equals(other.BaseClassId, classId, StringComparison.Ordinal))
            {
                other.BaseClassId = null;
            }

            if (other.ApplicableToClassIds is not null)
            {
                other.ApplicableToClassIds.RemoveAll(id => string.Equals(id, classId, StringComparison.Ordinal));
            }

            // Remove references pointing to the deleted class, and clean up opposite references.
            other.References.RemoveAll(r => string.Equals(r.TargetClassId, classId, StringComparison.Ordinal));

            for (int i = other.References.Count - 1; i >= 0; i--)
            {
                var r = other.References[i];
                if (!string.IsNullOrWhiteSpace(r.OppositeReferenceId) && deletedRefIds.Contains(r.OppositeReferenceId))
                {
                    if (r.IsDerivedOpposite)
                    {
                        other.References.RemoveAt(i);
                    }
                    else
                    {
                        r.OppositeReferenceId = null;
                        r.OppositeConflictPolicy = null;
                    }
                }
            }
        }

        string warning = ModelDefaults.BuildManualDeleteWarning("la clase", deletedName);
        IsDirty = true;
        LastWarning = warning;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(classId, warning);
    }

    public EditResult AddAttribute(string classId, string? name = null, string? typeId = null)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        if (cls.IsMarker)
        {
            throw new InvalidOperationException($"La clase marcadora '{cls.Name}' no admite atributos.");
        }

        string finalName = string.IsNullOrWhiteSpace(name)
            ? ModelDefaults.GenerateUniqueMemberName(cls, "NewAttribute")
            : name.Trim();

        string resolvedTypeId = string.IsNullOrWhiteSpace(typeId)
            ? ModelDefaults.EnsureDefaultTypeId(Package)
            : typeId;
        EnsureTypeExists(resolvedTypeId);

        string groupId = ModelDefaults.EnsureDefaultComponentGroup(Package, cls);
        string attrId = ModelDefaults.GenerateUniqueId(Package, "attr", $"{cls.Name}_{finalName}");
        string fieldKey = ModelDefaults.GenerateUniqueAttributeSerializationKey(cls, finalName);
        var defaultValue = ModelDefaults.GetDefaultValueForType(Package, resolvedTypeId, isNullable: false);

        cls.Attributes.Add(new AttributeDefinition
        {
            Id = attrId,
            Name = finalName,
            TypeId = resolvedTypeId,
            IsNullable = false,
            IsCollection = false,
            DefaultValue = defaultValue,
            ComponentGroupId = groupId,
            SerializationKey = fieldKey
        });

        IsDirty = true;
        LastWarning = null;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(attrId);
    }

    public EditResult RenameAttribute(string classId, string attributeId, string newName)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        var attr = RequireAttribute(cls, attributeId);
        string trimmed = RequireNonEmptyName(newName, "el atributo");

        if (string.Equals(attr.Name, trimmed, StringComparison.Ordinal))
        {
            return new EditResult(attr.Id);
        }

        string oldName = attr.Name;
        // Only change Name; keep Id and SerializationKey intact for saved-game compatibility.
        attr.Name = trimmed;

        string warning = ModelDefaults.BuildManualRenameWarning($"el atributo '{cls.Name}.{oldName}'", oldName, trimmed);
        IsDirty = true;
        LastWarning = warning;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(attr.Id, warning);
    }

    public EditResult UpdateAttribute(
        string classId,
        string attributeId,
        string typeId,
        bool isNullable,
        ModelValue? defaultValue)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        var attr = RequireAttribute(cls, attributeId);
        EnsureTypeExists(typeId);

        attr.TypeId = typeId;
        attr.IsNullable = isNullable;
        attr.DefaultValue = defaultValue;

        IsDirty = true;
        LastWarning = null;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(attr.Id);
    }

    public EditResult DeleteAttribute(string classId, string attributeId)
    {
        EnsureLoaded();
        var cls = RequireClass(classId);
        var attr = RequireAttribute(cls, attributeId);
        string deletedName = attr.Name;

        cls.Attributes.Remove(attr);

        // Clear any LinkAttribute.SourceTargetAttributeId referencing this attribute.
        foreach (var other in Package.Classes)
        {
            foreach (var reference in other.References)
            {
                if (reference.LinkAttributes is null)
                {
                    continue;
                }

                foreach (var linkAttr in reference.LinkAttributes)
                {
                    if (string.Equals(linkAttr.SourceTargetAttributeId, attributeId, StringComparison.Ordinal))
                    {
                        linkAttr.SourceTargetAttributeId = null;
                    }
                }
            }
        }

        string warning = ModelDefaults.BuildManualDeleteWarning("el atributo", $"{cls.Name}.{deletedName}");
        IsDirty = true;
        LastWarning = warning;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(attributeId, warning);
    }

    public EditResult AddReference(
        string ownerClassId,
        string? name = null,
        string? targetClassId = null,
        ReferenceCardinality cardinality = ReferenceCardinality.ZeroOrOne,
        bool isContainment = false)
    {
        EnsureLoaded();
        var owner = RequireClass(ownerClassId);
        if (owner.IsMarker)
        {
            throw new InvalidOperationException($"La clase marcadora '{owner.Name}' no admite referencias.");
        }

        var target = ResolveTargetClassForNewReference(owner, targetClassId);
        string finalName = string.IsNullOrWhiteSpace(name)
            ? ModelDefaults.GenerateUniqueMemberName(owner, "NewReference")
            : name.Trim();

        string refId = ModelDefaults.GenerateUniqueId(Package, "ref", $"{owner.Name}_{finalName}");
        var reference = new ReferenceDefinition
        {
            Id = refId,
            Name = finalName,
            TargetClassId = target.Id,
            Cardinality = cardinality,
            IsContainment = isContainment,
            DeletePolicy = isContainment ? DeletePolicy.Cascade : DeletePolicy.Orphan,
            IsUnique = true,
            IsOrdered = false
        };

        ModelDefaults.ApplyReferenceInvariants(Package, owner, reference, wasContainment: false);
        owner.References.Add(reference);

        IsDirty = true;
        LastWarning = null;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(refId);
    }

    public EditResult RenameReference(string ownerClassId, string referenceId, string newName)
    {
        EnsureLoaded();
        var owner = RequireClass(ownerClassId);
        var reference = RequireReference(owner, referenceId);
        string trimmed = RequireNonEmptyName(newName, "la referencia");

        if (string.Equals(reference.Name, trimmed, StringComparison.Ordinal))
        {
            return new EditResult(reference.Id);
        }

        string oldName = reference.Name;
        // Only change Name; keep Id and serialization keys intact.
        reference.Name = trimmed;

        string warning = ModelDefaults.BuildManualRenameWarning($"la referencia '{owner.Name}.{oldName}'", oldName, trimmed);
        IsDirty = true;
        LastWarning = warning;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(reference.Id, warning);
    }

    public EditResult UpdateReference(
        string ownerClassId,
        string referenceId,
        string targetClassId,
        ReferenceCardinality cardinality,
        bool isContainment)
    {
        EnsureLoaded();
        var owner = RequireClass(ownerClassId);
        var reference = RequireReference(owner, referenceId);
        var target = RequireClass(targetClassId);
        if (target.IsMarker)
        {
            throw new InvalidOperationException($"Una referencia no puede apuntar a la clase marcadora '{target.Name}'.");
        }

        bool wasContainment = reference.IsContainment;
        reference.TargetClassId = target.Id;
        reference.Cardinality = cardinality;
        reference.IsContainment = isContainment;

        // Keep oppositeConflictPolicy coherent if this reference has an opposite.
        if (!string.IsNullOrWhiteSpace(reference.OppositeReferenceId))
        {
            SyncOppositeConflictPolicy(reference);
        }

        ModelDefaults.ApplyReferenceInvariants(Package, owner, reference, wasContainment);

        IsDirty = true;
        LastWarning = null;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(reference.Id);
    }

    public EditResult DeleteReference(string ownerClassId, string referenceId)
    {
        EnsureLoaded();
        var owner = RequireClass(ownerClassId);
        var reference = RequireReference(owner, referenceId);
        string deletedName = reference.Name;
        string? oppositeId = reference.OppositeReferenceId;

        owner.References.Remove(reference);

        if (!string.IsNullOrWhiteSpace(oppositeId))
        {
            foreach (var other in Package.Classes)
            {
                var opp = other.References.FirstOrDefault(r =>
                    string.Equals(r.Id, oppositeId, StringComparison.Ordinal));
                if (opp is null)
                {
                    continue;
                }

                if (opp.IsDerivedOpposite)
                {
                    other.References.Remove(opp);
                }
                else
                {
                    opp.OppositeReferenceId = null;
                    opp.OppositeConflictPolicy = null;
                }

                break;
            }
        }

        string warning = ModelDefaults.BuildManualDeleteWarning("la referencia", $"{owner.Name}.{deletedName}");
        IsDirty = true;
        LastWarning = warning;
        NotifyChanged();
        NotifyDirtyStateChanged();
        return new EditResult(referenceId, warning);
    }

    public SaveResult Save()
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(ModelPath))
        {
            throw new InvalidOperationException("No hay una ruta de archivo asociada; usa SaveAs.");
        }

        return SaveAs(ModelPath);
    }

    public SaveResult SaveAs(string modelPath)
    {
        EnsureLoaded();
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);

        string normalizedPath = EnsureModelExtension(modelPath);
        string fullModelPath = Path.GetFullPath(normalizedPath);
        string fullLayoutPath = LayoutSerializer.GetDefaultLayoutPath(fullModelPath);

        string? modelBackupPath = CreateBackupIfExists(fullModelPath);
        string? layoutBackupPath = CreateBackupIfExists(fullLayoutPath);

        ModelSerializer.SaveToFile(Document!, fullModelPath);
        LayoutSerializer.SaveToFile(Layout!, fullLayoutPath);

        ModelPath = fullModelPath;
        LayoutPath = fullLayoutPath;
        IsDirty = false;

        NotifyDirtyStateChanged();
        return new SaveResult(fullModelPath, fullLayoutPath, modelBackupPath, layoutBackupPath);
    }

    public DiagramSnapshot BuildDiagramProjection()
    {
        EnsureLoaded();
        return DiagramProjection.Build(Document!, Layout!);
    }

    public ClassDefinition? GetClass(string classId)
    {
        EnsureLoaded();
        return Package.FindClass(classId);
    }

    public IReadOnlyList<TypeOption> GetAvailableTypes()
    {
        EnsureLoaded();
        var options = new List<TypeOption>();

        foreach (var dt in Package.DataTypes)
        {
            options.Add(new TypeOption(dt.Id, dt.Name, IsEnum: false, dt.PrimitiveKind, []));
        }

        foreach (var en in Package.Enums)
        {
            var members = en.Members.Select(m => new EnumMemberOption(m.Id, m.Name)).ToList();
            options.Add(new TypeOption(en.Id, $"{en.Name} (Enum)", IsEnum: true, PrimitiveKind: null, members));
        }

        return options;
    }

    public IReadOnlyList<ClassOption> GetClassOptions(bool includeMarkers = false)
    {
        EnsureLoaded();
        return Package.Classes
            .Where(c => includeMarkers || !c.IsMarker)
            .Select(c => new ClassOption(c.Id, c.Name, c.IsAbstract, c.IsMarker))
            .ToList();
    }

    private ModelPackage Package => Document!.Package;

    private void EnsureLoaded()
    {
        if (!IsLoaded)
        {
            throw new InvalidOperationException("No model document is currently loaded.");
        }
    }

    private ClassDefinition RequireClass(string classId)
    {
        var cls = Package.FindClass(classId);
        if (cls is null)
        {
            throw new InvalidOperationException($"No existe la clase '{classId}'.");
        }

        return cls;
    }

    private static AttributeDefinition RequireAttribute(ClassDefinition cls, string attributeId)
    {
        var attr = cls.Attributes.FirstOrDefault(a => string.Equals(a.Id, attributeId, StringComparison.Ordinal));
        if (attr is null)
        {
            throw new InvalidOperationException($"No existe el atributo '{attributeId}' en la clase '{cls.Name}'.");
        }

        return attr;
    }

    private static ReferenceDefinition RequireReference(ClassDefinition cls, string referenceId)
    {
        var reference = cls.References.FirstOrDefault(r => string.Equals(r.Id, referenceId, StringComparison.Ordinal));
        if (reference is null)
        {
            throw new InvalidOperationException($"No existe la referencia '{referenceId}' en la clase '{cls.Name}'.");
        }

        return reference;
    }

    private static string RequireNonEmptyName(string? name, string kindLabel)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException($"El nombre de {kindLabel} no puede estar vacío.", nameof(name));
        }

        return name.Trim();
    }

    private void EnsureTypeExists(string typeId)
    {
        bool found = Package.DataTypes.Any(d => string.Equals(d.Id, typeId, StringComparison.Ordinal)) ||
                     Package.Enums.Any(e => string.Equals(e.Id, typeId, StringComparison.Ordinal));
        if (!found)
        {
            throw new InvalidOperationException($"No existe el tipo '{typeId}' en el paquete.");
        }
    }

    private ClassDefinition ResolveTargetClassForNewReference(ClassDefinition owner, string? targetClassId)
    {
        if (!string.IsNullOrWhiteSpace(targetClassId))
        {
            var explicitTarget = RequireClass(targetClassId);
            if (explicitTarget.IsMarker)
            {
                throw new InvalidOperationException($"Una referencia no puede apuntar a la clase marcadora '{explicitTarget.Name}'.");
            }

            return explicitTarget;
        }

        var preferred = Package.Classes.FirstOrDefault(c =>
            !c.IsMarker && !string.Equals(c.Id, owner.Id, StringComparison.Ordinal));
        return preferred ?? owner;
    }

    private void SyncOppositeConflictPolicy(ReferenceDefinition reference)
    {
        foreach (var other in Package.Classes)
        {
            var opp = other.References.FirstOrDefault(r =>
                string.Equals(r.Id, reference.OppositeReferenceId, StringComparison.Ordinal));
            if (opp is null)
            {
                continue;
            }

            bool oppIsSingle = opp.Cardinality is ReferenceCardinality.One or ReferenceCardinality.ZeroOrOne;
            if (!reference.IsDerivedOpposite)
            {
                reference.OppositeConflictPolicy = oppIsSingle
                    ? (reference.OppositeConflictPolicy is OppositeConflictPolicy.Reject or OppositeConflictPolicy.Replace
                        ? reference.OppositeConflictPolicy
                        : OppositeConflictPolicy.Reject)
                    : OppositeConflictPolicy.NotApplicable;
            }

            bool thisIsSingle = reference.Cardinality is ReferenceCardinality.One or ReferenceCardinality.ZeroOrOne;
            if (!opp.IsDerivedOpposite)
            {
                opp.OppositeConflictPolicy = thisIsSingle
                    ? (opp.OppositeConflictPolicy is OppositeConflictPolicy.Reject or OppositeConflictPolicy.Replace
                        ? opp.OppositeConflictPolicy
                        : OppositeConflictPolicy.Reject)
                    : OppositeConflictPolicy.NotApplicable;
            }

            break;
        }
    }

    private NodePosition ComputeNextFreePosition()
    {
        if (Layout!.Nodes.Count == 0)
        {
            return new NodePosition(AutoLayoutCalculator.StartX, AutoLayoutCalculator.StartY);
        }

        var bounds = AutoLayoutCalculator.ComputeNodeBounds(Package, Layout);
        float maxRight = bounds.Count > 0
            ? bounds.Values.Max(b => b.Right)
            : AutoLayoutCalculator.StartX;

        return new NodePosition(MathF.Round(maxRight + AutoLayoutCalculator.HorizontalGap), AutoLayoutCalculator.StartY);
    }

    public static string EnsureModelExtension(string modelPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelPath);
        if (modelPath.EndsWith(".model.json", StringComparison.OrdinalIgnoreCase))
        {
            return modelPath;
        }

        if (modelPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return modelPath[..^5] + ".model.json";
        }

        return modelPath + ".model.json";
    }

    private static string? CreateBackupIfExists(string targetPath)
    {
        if (!File.Exists(targetPath))
        {
            return null;
        }

        string backupPath = targetPath + ".bak";
        File.Copy(targetPath, backupPath, overwrite: true);
        return backupPath;
    }

    private void NotifyChanged() => Changed?.Invoke();

    private void NotifyDirtyStateChanged() => DirtyStateChanged?.Invoke();
}
