using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Edit.Layout;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class AutoLayoutCalculatorTests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    [Fact]
    public void ComputeLayout_PlacesFrozenFixtureClassesByInheritanceDepthWithoutOverlaps()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var layout = AutoLayoutCalculator.ComputeLayout(doc.Package);

        Assert.Equal(DiagramLayout.CurrentSchemaVersion, layout.SchemaVersion);
        Assert.Equal(doc.Package.Classes.Count, layout.Nodes.Count);

        // Column 0: root (NamedEntity) and marker (QuestBound)
        Assert.Equal(AutoLayoutCalculator.StartX, layout.Nodes["cls_named_entity"].X);
        Assert.Equal(AutoLayoutCalculator.StartX, layout.Nodes["cls_quest_bound"].X);
        Assert.True(layout.Nodes["cls_quest_bound"].Y > layout.Nodes["cls_named_entity"].Y);

        // Column 1: direct subclasses of NamedEntity
        float col1X = AutoLayoutCalculator.StartX + AutoLayoutCalculator.HorizontalSpacing;
        Assert.Equal(col1X, layout.Nodes["cls_guild"].X);
        Assert.Equal(col1X, layout.Nodes["cls_character"].X);
        Assert.Equal(col1X, layout.Nodes["cls_item"].X);

        // Column 2: subclass of Item
        float col2X = AutoLayoutCalculator.StartX + (2 * AutoLayoutCalculator.HorizontalSpacing);
        Assert.Equal(col2X, layout.Nodes["cls_equipment"].X);

        // Every class must have a distinct position.
        Assert.Equal(layout.Nodes.Count, layout.Nodes.Values.Distinct().Count());
    }

    [Fact]
    public void EnsurePositions_PreservesSavedPositions_AddsMissing_AndDropsStale()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var existing = new DiagramLayout();
        existing.Nodes["cls_character"] = new NodePosition(999f, 555f);
        existing.Nodes["cls_deleted_old"] = new NodePosition(12f, 34f);

        var merged = AutoLayoutCalculator.EnsurePositions(doc.Package, existing);

        Assert.Equal(new NodePosition(999f, 555f), merged.Nodes["cls_character"]);
        Assert.False(merged.Nodes.ContainsKey("cls_deleted_old"));
        Assert.True(merged.Nodes.ContainsKey("cls_named_entity"));
        Assert.Equal(doc.Package.Classes.Count, merged.Nodes.Count);
    }

    [Fact]
    public void ComputeLayout_DoesNotHangOnInheritanceCycle()
    {
        var package = new ModelPackage
        {
            Id = "pkg_cycle",
            Name = "Cycle",
            Classes =
            [
                new ClassDefinition { Id = "cls_a", Name = "A", BaseClassId = "cls_b" },
                new ClassDefinition { Id = "cls_b", Name = "B", BaseClassId = "cls_a" }
            ]
        };

        var layout = AutoLayoutCalculator.ComputeLayout(package);

        Assert.Equal(2, layout.Nodes.Count);
        Assert.NotEqual(layout.Nodes["cls_a"], layout.Nodes["cls_b"]);
    }
}
