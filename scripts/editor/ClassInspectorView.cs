#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Modeling.Core.Model;
using Modeling.Edit;
using Modeling.Edit.Editing;
using Modeling.Edit.Help;
using Modeling.Edit.Shortcuts;

namespace Game.Editor;

/// <summary>
/// Thin Godot UI builder for the right-side class inspector (Stage B).
/// Delegates every model change to ModelEditingService and requests confirmation before deletions.
/// </summary>
public sealed class ClassInspectorView
{
    private static readonly Color SectionTitleColor = new(0.75f, 0.87f, 1.00f);
    private static readonly Color MutedInfoColor = new(0.70f, 0.74f, 0.80f);
    private static readonly Color DangerButtonColor = new(0.86f, 0.36f, 0.36f);
    private static readonly Color HighlightBorderColor = new(1.00f, 0.62f, 0.28f);
    private static readonly Color HighlightBgColor = new(0.26f, 0.20f, 0.14f);

    private readonly VBoxContainer _container;
    private readonly ModelEditingService _service;
    private readonly ShortcutManager _shortcuts;
    private readonly Action<string, bool> _reportStatus;
    private readonly Action<string, Action> _requestDeleteConfirmation;
    private readonly Action<string?> _onSelectedMemberChanged;
    private readonly Dictionary<string, PanelContainer> _memberCardsById = new(StringComparer.Ordinal);
    private string? _currentClassId;
    private string? _highlightedMemberId;

    public ClassInspectorView(
        VBoxContainer container,
        ModelEditingService service,
        ShortcutManager shortcuts,
        Action<string, bool> reportStatus,
        Action<string, Action> requestDeleteConfirmation,
        Action<string?> onSelectedMemberChanged)
    {
        _container = container;
        _service = service;
        _shortcuts = shortcuts;
        _reportStatus = reportStatus;
        _requestDeleteConfirmation = requestDeleteConfirmation;
        _onSelectedMemberChanged = onSelectedMemberChanged;
    }

    public void RequestDeleteClass(string classId)
    {
        if (!_service.IsLoaded || _service.GetClass(classId) is null)
        {
            return;
        }

        var impact = _service.GetDeleteClassImpact(classId);
        string details = BuildDeleteClassMessage(impact);
        _requestDeleteConfirmation(details, () =>
        {
            TryExecute(() =>
            {
                var result = _service.DeleteClass(classId);
                _reportStatus(
                    result.ManualCodeWarning ?? $"Clase '{impact.ElementName}' borrada.",
                    !string.IsNullOrEmpty(result.ManualCodeWarning));
            });
        });
    }

    public void RequestDeleteAttribute(string classId, string attributeId)
    {
        var cls = _service.GetClass(classId);
        var attr = cls?.Attributes.FirstOrDefault(a => string.Equals(a.Id, attributeId, StringComparison.Ordinal));
        if (cls is null || attr is null)
        {
            return;
        }

        string msg =
            $"¿Quieres borrar el dato '{attr.Name}' de '{cls.Name}'? Desaparecerá de esta clase.\n\n" +
            "Si alguna regla escrita a mano usa este dato, al generar verás dónde actualizarla.";
        _requestDeleteConfirmation(msg, () =>
        {
            TryExecute(() =>
            {
                var result = _service.DeleteAttribute(cls.Id, attr.Id);
                _reportStatus(
                    result.ManualCodeWarning ?? $"Dato '{attr.Name}' borrado.",
                    !string.IsNullOrEmpty(result.ManualCodeWarning));
            });
        });
    }

    public void RequestDeleteReference(string classId, string referenceId)
    {
        var cls = _service.GetClass(classId);
        var reference = cls?.References.FirstOrDefault(r => string.Equals(r.Id, referenceId, StringComparison.Ordinal));
        if (cls is null || reference is null)
        {
            return;
        }

        string extra = string.IsNullOrWhiteSpace(reference.OppositeReferenceId)
            ? string.Empty
            : " También se limpiará su enlace inverso.";
        string msg =
            $"¿Quieres borrar el enlace '{reference.Name}' de '{cls.Name}'? Se eliminará esta conexión.{extra}\n\n" +
            "Si alguna regla escrita a mano usa este enlace, al generar verás dónde actualizarla.";
        _requestDeleteConfirmation(msg, () =>
        {
            TryExecute(() =>
            {
                var result = _service.DeleteReference(cls.Id, reference.Id);
                _reportStatus(
                    result.ManualCodeWarning ?? $"Enlace '{reference.Name}' borrado.",
                    !string.IsNullOrEmpty(result.ManualCodeWarning));
            });
        });
    }

    public void Render(string? selectedClassId, string? highlightedMemberId = null)
    {
        _currentClassId = selectedClassId;
        _highlightedMemberId = highlightedMemberId;
        ClearContainer();

        if (!_service.IsLoaded)
        {
            AddMutedLabel(EditorCopy.InspectorNoSelectionHint);
            return;
        }

        if (string.IsNullOrWhiteSpace(selectedClassId))
        {
            AddMutedLabel(EditorCopy.InspectorNoSelectionHint);
            return;
        }

        var cls = _service.GetClass(selectedClassId);
        if (cls is null)
        {
            AddMutedLabel("La clase seleccionada ya no existe.");
            return;
        }

        BuildClassSection(cls);

        if (cls.IsMarker)
        {
            AddSeparator();
            AddMutedLabel("Esta caja es una etiqueta marcadora (de sí o no). Sus clases aplicables se conservan al guardar.");
            return;
        }

        AddSeparator();
        BuildAttributesSection(cls);

        AddSeparator();
        BuildReferencesSection(cls);

        if (cls.ValueRelations.Count > 0)
        {
            AddSeparator();
            BuildReadOnlyValueRelationsSummary(cls);
        }
    }

    private void BuildClassSection(ClassDefinition cls)
    {
        var headerLabel = CreateSectionLabel("Clase seleccionada");
        headerLabel.MouseFilter = Control.MouseFilterEnum.Stop;
        headerLabel.TooltipText = "Haz clic aquí (o en la caja del diagrama) para volver a seleccionar la clase completa.";
        headerLabel.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton mouseEvent && mouseEvent.Pressed && mouseEvent.ButtonIndex == MouseButton.Left)
            {
                headerLabel.GetViewport()?.GuiReleaseFocus();
                SelectMemberInPlace(null);
            }
        };
        _container.AddChild(headerLabel);

        // Name row
        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 6);
        var nameEdit = new LineEdit
        {
            Text = cls.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            PlaceholderText = "Nombre de la clase",
            TooltipText = EditorCopy.TooltipClassName
        };
        var renameBtn = new Button
        {
            Text = "Renombrar",
            TooltipText = EditorCopy.TooltipClassRename
        };

        void CommitRename()
        {
            TryExecute(() =>
            {
                var result = _service.RenameClass(cls.Id, nameEdit.Text);
                if (!string.IsNullOrEmpty(result.ManualCodeWarning))
                {
                    _reportStatus(result.ManualCodeWarning, true);
                }
            });
        }

        renameBtn.Pressed += CommitRename;
        nameEdit.TextSubmitted += _ => CommitRename();

        nameRow.AddChild(nameEdit);
        nameRow.AddChild(renameBtn);
        _container.AddChild(nameRow);

        if (!cls.IsMarker)
        {
            // Base class selector
            var baseRow = new HBoxContainer();
            baseRow.AddThemeConstantOverride("separation", 6);
            baseRow.AddChild(new Label { Text = "Hereda de:" });

            var baseOption = new OptionButton
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                TooltipText = EditorCopy.TooltipClassBase
            };
            var baseIds = new List<string?> { null };
            baseOption.AddItem("(Ninguna)");

            int selectedIdx = 0;
            foreach (var option in _service.GetClassOptions(includeMarkers: false))
            {
                if (string.Equals(option.Id, cls.Id, StringComparison.Ordinal))
                {
                    continue;
                }

                baseIds.Add(option.Id);
                baseOption.AddItem(option.Name);
                if (string.Equals(option.Id, cls.BaseClassId, StringComparison.Ordinal))
                {
                    selectedIdx = baseIds.Count - 1;
                }
            }

            baseOption.Selected = selectedIdx;
            baseOption.ItemSelected += index =>
            {
                string? targetBaseId = baseIds[(int)index];
                TryExecute(() =>
                {
                    _service.SetClassBaseClass(cls.Id, targetBaseId);
                    _reportStatus($"Herencia de '{cls.Name}' actualizada.", false);
                });
            };

            baseRow.AddChild(baseOption);
            _container.AddChild(baseRow);

            // Abstract checkbox
            var abstractCheck = new CheckBox
            {
                Text = "Clase abstracta (solo molde base)",
                ButtonPressed = cls.IsAbstract,
                TooltipText = EditorCopy.TooltipClassAbstract
            };
            abstractCheck.Toggled += pressed =>
            {
                TryExecute(() =>
                {
                    _service.SetClassAbstract(cls.Id, pressed);
                    _reportStatus($"'{cls.Name}' marcada como {(pressed ? "molde base (abstracta)" : "clase normal")}.", false);
                });
            };
            _container.AddChild(abstractCheck);
        }

        // Delete class button (respects user confirmation preference)
        var deleteBtn = CreateDangerButton("Borrar clase…");
        deleteBtn.TooltipText = EditorCopy.FormatTooltipWithShortcut(
            EditorCopy.TooltipClassDelete,
            _shortcuts,
            EditorActionId.DeleteSelected);
        deleteBtn.Pressed += () => RequestDeleteClass(cls.Id);
        _container.AddChild(deleteBtn);
    }

    private void BuildAttributesSection(ClassDefinition cls)
    {
        var headerRow = new HBoxContainer();
        var title = CreateSectionLabel($"Datos / Atributos ({cls.Attributes.Count})");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var addBtn = new Button
        {
            Text = "+ Atributo",
            TooltipText = EditorCopy.TooltipAddAttribute
        };
        addBtn.Pressed += () =>
        {
            TryExecute(() =>
            {
                _service.AddAttribute(cls.Id);
                _reportStatus($"Dato nuevo añadido a '{cls.Name}'. Puedes cambiarle el nombre y tipo a la derecha.", false);
            });
        };
        headerRow.AddChild(title);
        headerRow.AddChild(addBtn);
        _container.AddChild(headerRow);

        if (cls.Attributes.Count == 0)
        {
            AddMutedLabel(EditorCopy.InspectorEmptyAttributesHint);
            return;
        }

        var availableTypes = _service.GetAvailableTypes();
        foreach (var attr in cls.Attributes)
        {
            _container.AddChild(BuildAttributeCard(cls, attr, availableTypes));
        }
    }

    private PanelContainer BuildAttributeCard(
        ClassDefinition cls,
        AttributeDefinition attr,
        IReadOnlyList<TypeOption> availableTypes)
    {
        var card = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = EditorCopy.FormatTooltipWithShortcut(
                "Haz clic en esta tarjeta para seleccionar este dato y poder borrarlo con el teclado",
                _shortcuts,
                EditorActionId.DeleteSelected)
        };
        _memberCardsById[attr.Id] = card;
        if (string.Equals(attr.Id, _highlightedMemberId, StringComparison.Ordinal))
        {
            ApplyHighlightCardStyle(card);
        }

        card.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton mouseEvent && mouseEvent.Pressed && mouseEvent.ButtonIndex == MouseButton.Left)
            {
                card.GetViewport()?.GuiReleaseFocus();
                SelectMemberInPlace(attr.Id);
            }
        };

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        card.AddChild(vbox);

        // Row 1: Name + Rename + Delete
        var row1 = new HBoxContainer();
        row1.AddThemeConstantOverride("separation", 4);
        var nameEdit = new LineEdit
        {
            Text = attr.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = EditorCopy.TooltipAttributeName
        };
        nameEdit.FocusEntered += () => SelectMemberInPlace(attr.Id);
        var renameBtn = new Button
        {
            Text = "Renombrar",
            TooltipText = EditorCopy.TooltipAttributeRename
        };
        var deleteBtn = CreateDangerButton("×");
        deleteBtn.TooltipText = EditorCopy.FormatTooltipWithShortcut(
            EditorCopy.TooltipAttributeDelete,
            _shortcuts,
            EditorActionId.DeleteSelected);

        void CommitRename()
        {
            TryExecute(() =>
            {
                var result = _service.RenameAttribute(cls.Id, attr.Id, nameEdit.Text);
                if (!string.IsNullOrEmpty(result.ManualCodeWarning))
                {
                    _reportStatus(result.ManualCodeWarning, true);
                }
            });
        }

        renameBtn.Pressed += CommitRename;
        nameEdit.TextSubmitted += _ => CommitRename();
        deleteBtn.Pressed += () => RequestDeleteAttribute(cls.Id, attr.Id);

        row1.AddChild(nameEdit);
        row1.AddChild(renameBtn);
        row1.AddChild(deleteBtn);
        vbox.AddChild(row1);

        // Row 2: Type + Nullable
        var row2 = new HBoxContainer();
        row2.AddThemeConstantOverride("separation", 6);
        var typeOption = new OptionButton
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = EditorCopy.TooltipAttributeType
        };
        int selectedTypeIndex = 0;
        for (int i = 0; i < availableTypes.Count; i++)
        {
            typeOption.AddItem(FormatFriendlyTypeLabel(availableTypes[i]));
            if (string.Equals(availableTypes[i].Id, attr.TypeId, StringComparison.Ordinal))
            {
                selectedTypeIndex = i;
            }
        }

        typeOption.Selected = selectedTypeIndex;
        var nullableCheck = new CheckBox
        {
            Text = "Opcional",
            ButtonPressed = attr.IsNullable,
            TooltipText = EditorCopy.TooltipAttributeNullable
        };

        typeOption.ItemSelected += index =>
        {
            string newTypeId = availableTypes[(int)index].Id;
            var newDefault = ModelDefaults.GetDefaultValueForType(_service.Document!.Package, newTypeId, attr.IsNullable);
            TryExecute(() =>
            {
                _service.UpdateAttribute(cls.Id, attr.Id, newTypeId, attr.IsNullable, newDefault);
                _reportStatus($"Tipo de '{attr.Name}' actualizado.", false);
            });
        };

        nullableCheck.Toggled += pressed =>
        {
            var newDefault = pressed
                ? attr.DefaultValue
                : attr.DefaultValue ?? ModelDefaults.GetDefaultValueForType(_service.Document!.Package, attr.TypeId, isNullable: false);
            TryExecute(() =>
            {
                _service.UpdateAttribute(cls.Id, attr.Id, attr.TypeId, pressed, newDefault);
                _reportStatus($"'{attr.Name}' ahora {(pressed ? "puede quedar vacío" : "siempre tendrá un valor")}.", false);
            });
        };

        row2.AddChild(typeOption);
        row2.AddChild(nullableCheck);
        vbox.AddChild(row2);

        // Row 3: Default value (OptionButton for Enum, LineEdit for primitives)
        var currentType = availableTypes.FirstOrDefault(t => string.Equals(t.Id, attr.TypeId, StringComparison.Ordinal));
        var row3 = new HBoxContainer();
        row3.AddThemeConstantOverride("separation", 6);
        row3.AddChild(new Label { Text = "Valor inicial:" });

        if (currentType is { IsEnum: true })
        {
            var enumOption = new OptionButton
            {
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                TooltipText = EditorCopy.TooltipAttributeDefault
            };
            var memberIds = new List<string?>();
            if (attr.IsNullable)
            {
                memberIds.Add(null);
                enumOption.AddItem("(vacío)");
            }

            int selectedMember = 0;
            foreach (var member in currentType.EnumMembers)
            {
                memberIds.Add(member.Id);
                enumOption.AddItem(member.Name);
                if (attr.DefaultValue?.Kind == ModelValueKind.String &&
                    string.Equals(attr.DefaultValue.StringValue, member.Id, StringComparison.Ordinal))
                {
                    selectedMember = memberIds.Count - 1;
                }
            }

            enumOption.Selected = selectedMember;
            enumOption.ItemSelected += index =>
            {
                string? chosenId = memberIds[(int)index];
                ModelValue? value = chosenId is null ? null : ModelValue.FromString(chosenId);
                TryExecute(() =>
                {
                    _service.UpdateAttribute(cls.Id, attr.Id, attr.TypeId, attr.IsNullable, value);
                    _reportStatus($"Valor inicial de '{attr.Name}' actualizado.", false);
                });
            };
            row3.AddChild(enumOption);
        }
        else
        {
            var defaultEdit = new LineEdit
            {
                Text = ModelDefaults.FormatDefaultValueForEditor(_service.Document!.Package, attr),
                SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
                PlaceholderText = attr.IsNullable ? "(vacío)" : "(valor inicial)",
                TooltipText = EditorCopy.TooltipAttributeDefault
            };
            var applyBtn = new Button
            {
                Text = "OK",
                TooltipText = EditorCopy.TooltipAttributeDefaultApply
            };

            void CommitDefault()
            {
                if (!ModelDefaults.TryParseDefaultValue(
                    _service.Document!.Package,
                    attr.TypeId,
                    attr.IsNullable,
                    defaultEdit.Text,
                    out var parsed,
                    out var error))
                {
                    _reportStatus(error ?? "El valor inicial escrito no es válido para este tipo.", true);
                    return;
                }

                TryExecute(() =>
                {
                    _service.UpdateAttribute(cls.Id, attr.Id, attr.TypeId, attr.IsNullable, parsed);
                    _reportStatus($"Valor inicial de '{attr.Name}' actualizado.", false);
                });
            }

            applyBtn.Pressed += CommitDefault;
            defaultEdit.TextSubmitted += _ => CommitDefault();
            row3.AddChild(defaultEdit);
            row3.AddChild(applyBtn);
        }

        vbox.AddChild(row3);
        return card;
    }

    private void BuildReferencesSection(ClassDefinition cls)
    {
        var headerRow = new HBoxContainer();
        var title = CreateSectionLabel($"Enlaces / Referencias ({cls.References.Count})");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var addBtn = new Button
        {
            Text = "+ Referencia",
            TooltipText = EditorCopy.TooltipAddReference
        };
        addBtn.Pressed += () =>
        {
            TryExecute(() =>
            {
                _service.AddReference(cls.Id);
                _reportStatus($"Enlace nuevo añadido a '{cls.Name}'. Elige a qué clase apunta y cuántos elementos enlaza.", false);
            });
        };
        headerRow.AddChild(title);
        headerRow.AddChild(addBtn);
        _container.AddChild(headerRow);

        if (cls.References.Count == 0)
        {
            AddMutedLabel(EditorCopy.InspectorEmptyReferencesHint);
            return;
        }

        var targetClasses = _service.GetClassOptions(includeMarkers: false);
        foreach (var reference in cls.References)
        {
            _container.AddChild(BuildReferenceCard(cls, reference, targetClasses));
        }
    }

    private PanelContainer BuildReferenceCard(
        ClassDefinition cls,
        ReferenceDefinition reference,
        IReadOnlyList<ClassOption> targetClasses)
    {
        var card = new PanelContainer
        {
            MouseFilter = Control.MouseFilterEnum.Stop,
            TooltipText = EditorCopy.FormatTooltipWithShortcut(
                "Haz clic en esta tarjeta para seleccionar este enlace y poder borrarlo con el teclado",
                _shortcuts,
                EditorActionId.DeleteSelected)
        };
        _memberCardsById[reference.Id] = card;
        if (string.Equals(reference.Id, _highlightedMemberId, StringComparison.Ordinal))
        {
            ApplyHighlightCardStyle(card);
        }

        card.GuiInput += @event =>
        {
            if (@event is InputEventMouseButton mouseEvent && mouseEvent.Pressed && mouseEvent.ButtonIndex == MouseButton.Left)
            {
                card.GetViewport()?.GuiReleaseFocus();
                SelectMemberInPlace(reference.Id);
            }
        };

        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        card.AddChild(vbox);

        // Row 1: Name + Rename + Delete
        var row1 = new HBoxContainer();
        row1.AddThemeConstantOverride("separation", 4);
        var nameEdit = new LineEdit
        {
            Text = reference.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = EditorCopy.TooltipReferenceName
        };
        nameEdit.FocusEntered += () => SelectMemberInPlace(reference.Id);
        var renameBtn = new Button
        {
            Text = "Renombrar",
            TooltipText = EditorCopy.TooltipReferenceRename
        };
        var deleteBtn = CreateDangerButton("×");
        deleteBtn.TooltipText = EditorCopy.FormatTooltipWithShortcut(
            EditorCopy.TooltipReferenceDelete,
            _shortcuts,
            EditorActionId.DeleteSelected);

        void CommitRename()
        {
            TryExecute(() =>
            {
                var result = _service.RenameReference(cls.Id, reference.Id, nameEdit.Text);
                if (!string.IsNullOrEmpty(result.ManualCodeWarning))
                {
                    _reportStatus(result.ManualCodeWarning, true);
                }
            });
        }

        renameBtn.Pressed += CommitRename;
        nameEdit.TextSubmitted += _ => CommitRename();
        deleteBtn.Pressed += () => RequestDeleteReference(cls.Id, reference.Id);

        row1.AddChild(nameEdit);
        row1.AddChild(renameBtn);
        row1.AddChild(deleteBtn);
        vbox.AddChild(row1);

        if (reference.IsDerivedOpposite)
        {
            var derivedNote = new Label
            {
                Text = "Enlace inverso automático (se conserva intacto al guardar).",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            derivedNote.AddThemeColorOverride("font_color", MutedInfoColor);
            vbox.AddChild(derivedNote);
            return card;
        }

        // Row 2: Target class + Cardinality
        var row2 = new HBoxContainer();
        row2.AddThemeConstantOverride("separation", 6);
        var targetOption = new OptionButton
        {
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            TooltipText = EditorCopy.TooltipReferenceTarget
        };
        int selectedTarget = 0;
        for (int i = 0; i < targetClasses.Count; i++)
        {
            targetOption.AddItem(targetClasses[i].Name);
            if (string.Equals(targetClasses[i].Id, reference.TargetClassId, StringComparison.Ordinal))
            {
                selectedTarget = i;
            }
        }

        targetOption.Selected = selectedTarget;

        var cardinalities = new[]
        {
            (ReferenceCardinality.One, "1 (obligatorio)"),
            (ReferenceCardinality.ZeroOrOne, "0..1 (opcional)"),
            (ReferenceCardinality.ZeroOrMany, "0..* (varios)"),
            (ReferenceCardinality.OneOrMany, "1..* (al menos uno)")
        };
        var cardOption = new OptionButton
        {
            TooltipText = EditorCopy.TooltipReferenceCardinality
        };
        int selectedCard = 0;
        for (int i = 0; i < cardinalities.Length; i++)
        {
            cardOption.AddItem(cardinalities[i].Item2);
            if (cardinalities[i].Item1 == reference.Cardinality)
            {
                selectedCard = i;
            }
        }

        cardOption.Selected = selectedCard;

        targetOption.ItemSelected += index =>
        {
            string newTargetId = targetClasses[(int)index].Id;
            TryExecute(() =>
            {
                _service.UpdateReference(cls.Id, reference.Id, newTargetId, reference.Cardinality, reference.IsContainment);
                _reportStatus($"Destino del enlace '{reference.Name}' actualizado.", false);
            });
        };

        cardOption.ItemSelected += index =>
        {
            var newCard = cardinalities[(int)index].Item1;
            TryExecute(() =>
            {
                _service.UpdateReference(cls.Id, reference.Id, reference.TargetClassId, newCard, reference.IsContainment);
                _reportStatus($"Cantidad del enlace '{reference.Name}' actualizada.", false);
            });
        };

        row2.AddChild(targetOption);
        row2.AddChild(cardOption);
        vbox.AddChild(row2);

        // Row 3: Containment checkbox
        var containmentCheck = new CheckBox
        {
            Text = "Contención (se borra con el dueño)",
            ButtonPressed = reference.IsContainment,
            TooltipText = EditorCopy.TooltipReferenceContainment
        };
        containmentCheck.Toggled += pressed =>
        {
            TryExecute(() =>
            {
                _service.UpdateReference(cls.Id, reference.Id, reference.TargetClassId, reference.Cardinality, pressed);
                _reportStatus(
                    pressed
                        ? $"'{reference.Name}' ahora es de contención (los elementos se borrarán junto con '{cls.Name}')."
                        : $"'{reference.Name}' ahora es un enlace normal.",
                    false);
            });
        };
        vbox.AddChild(containmentCheck);

        if (reference.LinkAttributes is { Count: > 0 } || !string.IsNullOrWhiteSpace(reference.OppositeReferenceId))
        {
            var advNote = new Label
            {
                Text = "Tiene reglas extra configuradas que se conservan intactas al guardar.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            advNote.AddThemeColorOverride("font_color", MutedInfoColor);
            vbox.AddChild(advNote);
        }

        return card;
    }

    private void BuildReadOnlyValueRelationsSummary(ClassDefinition cls)
    {
        AddSectionHeader($"Listas de valores ({cls.ValueRelations.Count})");
        foreach (var vrel in cls.ValueRelations)
        {
            AddMutedLabel($"≡ {vrel.Name} (se conserva intacta al guardar)");
        }
    }

    private static string FormatFriendlyTypeLabel(TypeOption option)
    {
        if (option.IsEnum)
        {
            return option.Name.Replace(" (Enum)", " (Opciones)", StringComparison.Ordinal);
        }

        return option.PrimitiveKind switch
        {
            PrimitiveKind.String => "Texto (String)",
            PrimitiveKind.Int32 => "Número entero (Int32)",
            PrimitiveKind.Int64 => "Número largo (Int64)",
            PrimitiveKind.Single or PrimitiveKind.Double or PrimitiveKind.Decimal => $"Número decimal ({option.Name})",
            PrimitiveKind.Boolean => "Sí / No (Boolean)",
            _ => option.Name
        };
    }

    private static string BuildDeleteClassMessage(DeleteImpact impact)
    {
        var extras = new List<string>();
        if (impact.AffectedSubclasses > 0)
        {
            extras.Add($"se quitará la herencia en {impact.AffectedSubclasses} subclase(s)");
        }

        if (impact.AffectedIncomingReferences > 0)
        {
            extras.Add($"se eliminarán {impact.AffectedIncomingReferences} enlace(s) que apuntaban a ella");
        }

        if (impact.AffectedOppositeReferences > 0)
        {
            extras.Add($"se limpiarán {impact.AffectedOppositeReferences} enlace(s) inversos");
        }

        string consequence = extras.Count == 0
            ? "Desaparecerá del diagrama."
            : $"Desaparecerá del diagrama y además {string.Join(", ", extras)}.";

        return $"¿Quieres borrar la clase '{impact.ElementName}'? {consequence}\n\n" +
               "Si hay reglas escritas a mano que dependan de esta clase, al generar verás dónde actualizarlas.";
    }

    private void TryExecute(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _reportStatus($"No se pudo aplicar el cambio: {ex.Message}", true);
            Render(_currentClassId, _highlightedMemberId);
        }
    }

    private static void ApplyHighlightCardStyle(PanelContainer card)
    {
        var style = new StyleBoxFlat
        {
            BgColor = HighlightBgColor,
            BorderColor = HighlightBorderColor,
            BorderWidthLeft = 2,
            BorderWidthTop = 2,
            BorderWidthRight = 2,
            BorderWidthBottom = 2,
            CornerRadiusTopLeft = 4,
            CornerRadiusTopRight = 4,
            CornerRadiusBottomLeft = 4,
            CornerRadiusBottomRight = 4,
            ContentMarginLeft = 6f,
            ContentMarginRight = 6f,
            ContentMarginTop = 6f,
            ContentMarginBottom = 6f
        };
        card.AddThemeStyleboxOverride("panel", style);
    }

    private void AddSectionHeader(string text)
    {
        _container.AddChild(CreateSectionLabel(text));
    }

    private static Label CreateSectionLabel(string text)
    {
        var label = new Label { Text = text };
        label.AddThemeColorOverride("font_color", SectionTitleColor);
        return label;
    }

    private void AddMutedLabel(string text)
    {
        var label = new Label
        {
            Text = text,
            AutowrapMode = TextServer.AutowrapMode.WordSmart
        };
        label.AddThemeColorOverride("font_color", MutedInfoColor);
        _container.AddChild(label);
    }

    private void AddSeparator()
    {
        _container.AddChild(new HSeparator());
    }

    private static Button CreateDangerButton(string text)
    {
        var button = new Button { Text = text };
        button.AddThemeColorOverride("font_color", DangerButtonColor);
        return button;
    }

    private void SelectMemberInPlace(string? memberId)
    {
        if (string.Equals(_highlightedMemberId, memberId, StringComparison.Ordinal))
        {
            return;
        }

        _highlightedMemberId = memberId;
        foreach (var (id, panel) in _memberCardsById)
        {
            if (!GodotObject.IsInstanceValid(panel))
            {
                continue;
            }

            if (string.Equals(id, _highlightedMemberId, StringComparison.Ordinal))
            {
                ApplyHighlightCardStyle(panel);
            }
            else
            {
                panel.RemoveThemeStyleboxOverride("panel");
            }
        }

        _onSelectedMemberChanged(memberId);
    }

    private void ClearContainer()
    {
        _memberCardsById.Clear();
        var children = _container.GetChildren();
        foreach (Node child in children)
        {
            _container.RemoveChild(child);
            child.QueueFree();
        }
    }
}
