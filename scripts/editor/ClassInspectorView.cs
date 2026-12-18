#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Modeling.Core.Model;
using Modeling.Edit;
using Modeling.Edit.Editing;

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

    private readonly VBoxContainer _container;
    private readonly ModelEditingService _service;
    private readonly Action<string, bool> _reportStatus;
    private readonly Action<string, Action> _requestDeleteConfirmation;
    private string? _currentClassId;

    public ClassInspectorView(
        VBoxContainer container,
        ModelEditingService service,
        Action<string, bool> reportStatus,
        Action<string, Action> requestDeleteConfirmation)
    {
        _container = container;
        _service = service;
        _reportStatus = reportStatus;
        _requestDeleteConfirmation = requestDeleteConfirmation;
    }

    public void Render(string? selectedClassId)
    {
        _currentClassId = selectedClassId;
        ClearContainer();

        if (!_service.IsLoaded)
        {
            AddMutedLabel("Abre un archivo *.model.json para inspeccionar y editar sus clases.");
            return;
        }

        if (string.IsNullOrWhiteSpace(selectedClassId))
        {
            AddMutedLabel("Haz clic en una clase del diagrama para editar su nombre, herencia, atributos y referencias.");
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
            AddMutedLabel("Clase marcadora (etiqueta). Sus clases aplicables se conservan intactas al guardar.");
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
        AddSectionHeader("Clase seleccionada");

        // Name row
        var nameRow = new HBoxContainer();
        nameRow.AddThemeConstantOverride("separation", 6);
        var nameEdit = new LineEdit
        {
            Text = cls.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill,
            PlaceholderText = "Nombre de clase"
        };
        var renameBtn = new Button { Text = "Renombrar" };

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

            var baseOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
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
                Text = "Clase abstracta",
                ButtonPressed = cls.IsAbstract
            };
            abstractCheck.Toggled += pressed =>
            {
                TryExecute(() =>
                {
                    _service.SetClassAbstract(cls.Id, pressed);
                    _reportStatus($"Clase '{cls.Name}' marcada como {(pressed ? "abstracta" : "concreta")}.", false);
                });
            };
            _container.AddChild(abstractCheck);
        }

        // Delete class button (always with confirmation)
        var deleteBtn = CreateDangerButton("Borrar clase…");
        deleteBtn.Pressed += () =>
        {
            var impact = _service.GetDeleteClassImpact(cls.Id);
            string details = BuildDeleteClassMessage(impact);
            _requestDeleteConfirmation(details, () =>
            {
                TryExecute(() =>
                {
                    var result = _service.DeleteClass(cls.Id);
                    _reportStatus(
                        result.ManualCodeWarning ?? $"Clase '{impact.ElementName}' borrada.",
                        !string.IsNullOrEmpty(result.ManualCodeWarning));
                });
            });
        };
        _container.AddChild(deleteBtn);
    }

    private void BuildAttributesSection(ClassDefinition cls)
    {
        var headerRow = new HBoxContainer();
        var title = CreateSectionLabel($"Atributos ({cls.Attributes.Count})");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var addBtn = new Button { Text = "+ Atributo" };
        addBtn.Pressed += () =>
        {
            TryExecute(() =>
            {
                _service.AddAttribute(cls.Id);
                _reportStatus($"Atributo añadido a '{cls.Name}' con ID y clave automáticos.", false);
            });
        };
        headerRow.AddChild(title);
        headerRow.AddChild(addBtn);
        _container.AddChild(headerRow);

        if (cls.Attributes.Count == 0)
        {
            AddMutedLabel("Sin atributos propios.");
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
        var card = new PanelContainer();
        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        card.AddChild(vbox);

        // Row 1: Name + Rename + Delete
        var row1 = new HBoxContainer();
        row1.AddThemeConstantOverride("separation", 4);
        var nameEdit = new LineEdit
        {
            Text = attr.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        var renameBtn = new Button { Text = "Renombrar" };
        var deleteBtn = CreateDangerButton("×");
        deleteBtn.TooltipText = "Borrar atributo";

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
        deleteBtn.Pressed += () =>
        {
            string msg =
                $"¿Seguro que quieres borrar el atributo '{cls.Name}.{attr.Name}'?\n\n" +
                ModelDefaults.BuildManualDeleteWarning("el atributo", $"{cls.Name}.{attr.Name}");
            _requestDeleteConfirmation(msg, () =>
            {
                TryExecute(() =>
                {
                    var result = _service.DeleteAttribute(cls.Id, attr.Id);
                    _reportStatus(
                        result.ManualCodeWarning ?? $"Atributo '{attr.Name}' borrado.",
                        !string.IsNullOrEmpty(result.ManualCodeWarning));
                });
            });
        };

        row1.AddChild(nameEdit);
        row1.AddChild(renameBtn);
        row1.AddChild(deleteBtn);
        vbox.AddChild(row1);

        // Row 2: Type + Nullable
        var row2 = new HBoxContainer();
        row2.AddThemeConstantOverride("separation", 6);
        var typeOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        int selectedTypeIndex = 0;
        for (int i = 0; i < availableTypes.Count; i++)
        {
            typeOption.AddItem(availableTypes[i].Name);
            if (string.Equals(availableTypes[i].Id, attr.TypeId, StringComparison.Ordinal))
            {
                selectedTypeIndex = i;
            }
        }

        typeOption.Selected = selectedTypeIndex;
        var nullableCheck = new CheckBox
        {
            Text = "Opcional",
            ButtonPressed = attr.IsNullable
        };

        typeOption.ItemSelected += index =>
        {
            string newTypeId = availableTypes[(int)index].Id;
            var newDefault = ModelDefaults.GetDefaultValueForType(_service.Document!.Package, newTypeId, attr.IsNullable);
            TryExecute(() =>
            {
                _service.UpdateAttribute(cls.Id, attr.Id, newTypeId, attr.IsNullable, newDefault);
                _reportStatus($"Tipo de '{cls.Name}.{attr.Name}' actualizado.", false);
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
                _reportStatus($"Nulabilidad de '{cls.Name}.{attr.Name}' actualizada.", false);
            });
        };

        row2.AddChild(typeOption);
        row2.AddChild(nullableCheck);
        vbox.AddChild(row2);

        // Row 3: Default value (OptionButton for Enum, LineEdit for primitives)
        var currentType = availableTypes.FirstOrDefault(t => string.Equals(t.Id, attr.TypeId, StringComparison.Ordinal));
        var row3 = new HBoxContainer();
        row3.AddThemeConstantOverride("separation", 6);
        row3.AddChild(new Label { Text = "Por defecto:" });

        if (currentType is { IsEnum: true })
        {
            var enumOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
            var memberIds = new List<string?>();
            if (attr.IsNullable)
            {
                memberIds.Add(null);
                enumOption.AddItem("(ninguno)");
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
                    _reportStatus($"Valor por defecto de '{cls.Name}.{attr.Name}' actualizado.", false);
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
                PlaceholderText = attr.IsNullable ? "(vacío = null)" : "(valor por defecto)"
            };
            var applyBtn = new Button { Text = "OK" };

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
                    _reportStatus(error ?? "Valor por defecto inválido.", true);
                    return;
                }

                TryExecute(() =>
                {
                    _service.UpdateAttribute(cls.Id, attr.Id, attr.TypeId, attr.IsNullable, parsed);
                    _reportStatus($"Valor por defecto de '{cls.Name}.{attr.Name}' actualizado.", false);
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
        var title = CreateSectionLabel($"Referencias ({cls.References.Count})");
        title.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        var addBtn = new Button { Text = "+ Referencia" };
        addBtn.Pressed += () =>
        {
            TryExecute(() =>
            {
                _service.AddReference(cls.Id);
                _reportStatus($"Referencia añadida a '{cls.Name}' con valores por defecto razonables.", false);
            });
        };
        headerRow.AddChild(title);
        headerRow.AddChild(addBtn);
        _container.AddChild(headerRow);

        if (cls.References.Count == 0)
        {
            AddMutedLabel("Sin referencias salientes.");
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
        var card = new PanelContainer();
        var vbox = new VBoxContainer();
        vbox.AddThemeConstantOverride("separation", 4);
        card.AddChild(vbox);

        // Row 1: Name + Rename + Delete
        var row1 = new HBoxContainer();
        row1.AddThemeConstantOverride("separation", 4);
        var nameEdit = new LineEdit
        {
            Text = reference.Name,
            SizeFlagsHorizontal = Control.SizeFlags.ExpandFill
        };
        var renameBtn = new Button { Text = "Renombrar" };
        var deleteBtn = CreateDangerButton("×");
        deleteBtn.TooltipText = "Borrar referencia";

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
        deleteBtn.Pressed += () =>
        {
            string extra = string.IsNullOrWhiteSpace(reference.OppositeReferenceId)
                ? string.Empty
                : "\nTambién se desvinculará/limpiará su referencia opuesta.";
            string msg =
                $"¿Seguro que quieres borrar la referencia '{cls.Name}.{reference.Name}'?{extra}\n\n" +
                ModelDefaults.BuildManualDeleteWarning("la referencia", $"{cls.Name}.{reference.Name}");
            _requestDeleteConfirmation(msg, () =>
            {
                TryExecute(() =>
                {
                    var result = _service.DeleteReference(cls.Id, reference.Id);
                    _reportStatus(
                        result.ManualCodeWarning ?? $"Referencia '{reference.Name}' borrada.",
                        !string.IsNullOrEmpty(result.ManualCodeWarning));
                });
            });
        };

        row1.AddChild(nameEdit);
        row1.AddChild(renameBtn);
        row1.AddChild(deleteBtn);
        vbox.AddChild(row1);

        if (reference.IsDerivedOpposite)
        {
            var derivedNote = new Label
            {
                Text = "Referencia opuesta derivada (se conserva intacta al guardar).",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            derivedNote.AddThemeColorOverride("font_color", MutedInfoColor);
            vbox.AddChild(derivedNote);
            return card;
        }

        // Row 2: Target class + Cardinality
        var row2 = new HBoxContainer();
        row2.AddThemeConstantOverride("separation", 6);
        var targetOption = new OptionButton { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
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
            (ReferenceCardinality.One, "1"),
            (ReferenceCardinality.ZeroOrOne, "0..1"),
            (ReferenceCardinality.ZeroOrMany, "0..*"),
            (ReferenceCardinality.OneOrMany, "1..*")
        };
        var cardOption = new OptionButton();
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
                _reportStatus($"Destino de '{cls.Name}.{reference.Name}' actualizado.", false);
            });
        };

        cardOption.ItemSelected += index =>
        {
            var newCard = cardinalities[(int)index].Item1;
            TryExecute(() =>
            {
                _service.UpdateReference(cls.Id, reference.Id, reference.TargetClassId, newCard, reference.IsContainment);
                _reportStatus($"Cardinalidad de '{cls.Name}.{reference.Name}' actualizada.", false);
            });
        };

        row2.AddChild(targetOption);
        row2.AddChild(cardOption);
        vbox.AddChild(row2);

        // Row 3: Containment checkbox
        var containmentCheck = new CheckBox
        {
            Text = "Contención (borrado en cascada)",
            ButtonPressed = reference.IsContainment
        };
        containmentCheck.Toggled += pressed =>
        {
            TryExecute(() =>
            {
                _service.UpdateReference(cls.Id, reference.Id, reference.TargetClassId, reference.Cardinality, pressed);
                _reportStatus($"Contención de '{cls.Name}.{reference.Name}' actualizada.", false);
            });
        };
        vbox.AddChild(containmentCheck);

        if (reference.LinkAttributes is { Count: > 0 } || !string.IsNullOrWhiteSpace(reference.OppositeReferenceId))
        {
            var advNote = new Label
            {
                Text = "Conserva reglas avanzadas (opuesto / atributos de enlace) al guardar.",
                AutowrapMode = TextServer.AutowrapMode.WordSmart
            };
            advNote.AddThemeColorOverride("font_color", MutedInfoColor);
            vbox.AddChild(advNote);
        }

        return card;
    }

    private void BuildReadOnlyValueRelationsSummary(ClassDefinition cls)
    {
        AddSectionHeader($"Relaciones de valor ({cls.ValueRelations.Count})");
        foreach (var vrel in cls.ValueRelations)
        {
            AddMutedLabel($"≡ {vrel.Name} (solo lectura; se conserva intacta al guardar)");
        }
    }

    private static string BuildDeleteClassMessage(DeleteImpact impact)
    {
        var lines = new List<string>
        {
            $"¿Seguro que quieres borrar la clase '{impact.ElementName}'?"
        };

        if (impact.AffectedSubclasses > 0)
        {
            lines.Add($"• Se quitará la herencia en {impact.AffectedSubclasses} subclase(s).");
        }

        if (impact.AffectedIncomingReferences > 0)
        {
            lines.Add($"• Se eliminarán {impact.AffectedIncomingReferences} referencia(s) entrante(s) que apuntan a esta clase.");
        }

        if (impact.AffectedOppositeReferences > 0)
        {
            lines.Add($"• Se limpiarán {impact.AffectedOppositeReferences} referencia(s) opuesta(s).");
        }

        lines.Add(string.Empty);
        lines.Add(ModelDefaults.BuildManualDeleteWarning("la clase", impact.ElementName));
        return string.Join("\n", lines);
    }

    private void TryExecute(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            _reportStatus($"Error: {ex.Message}", true);
            Render(_currentClassId);
        }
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

    private void ClearContainer()
    {
        var children = _container.GetChildren();
        foreach (Node child in children)
        {
            _container.RemoveChild(child);
            child.QueueFree();
        }
    }
}
