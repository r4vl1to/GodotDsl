using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Edit.Layout;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class AutoLayoutCalculatorTests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    private static string LiveInventoryModelPath =>
        Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..",
            "samples", "Pilot.Inventory", "inventory.model.json"));

    [Fact]
    public void ComputeLayout_PlacesFrozenFixtureTopDownByInheritanceLevels_WithZeroOverlaps()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var layout = AutoLayoutCalculator.ComputeLayout(doc.Package);

        Assert.Equal(DiagramLayout.CurrentSchemaVersion, layout.SchemaVersion);
        Assert.Equal(doc.Package.Classes.Count, layout.Nodes.Count);

        // Level 0 (top): root NamedEntity and marker QuestBound (placed above its target Character)
        Assert.Equal(AutoLayoutCalculator.StartY, layout.Nodes["cls_named_entity"].Y);
        Assert.Equal(AutoLayoutCalculator.StartY, layout.Nodes["cls_quest_bound"].Y);

        // Level 1 (middle): direct subclasses of NamedEntity share a row below Level 0
        float level1Y = layout.Nodes["cls_character"].Y;
        Assert.True(level1Y > layout.Nodes["cls_named_entity"].Y);
        Assert.Equal(level1Y, layout.Nodes["cls_guild"].Y);
        Assert.Equal(level1Y, layout.Nodes["cls_item"].Y);

        // Level 2 (bottom): Equipment (subclass of Item) is strictly below Level 1
        Assert.True(layout.Nodes["cls_equipment"].Y > level1Y);

        AssertNoPairwiseOverlap(doc.Package, layout);
    }

    [Fact]
    public void ComputeLayout_RespectsTallMeasuredGodotSizes_WithZeroOverlaps()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var simulatedGodotSizes = new Dictionary<string, NodeSize>(StringComparer.Ordinal)
        {
            ["cls_character"] = new NodeSize(420f, 540f),
            ["cls_item"] = new NodeSize(360f, 260f),
            ["cls_equipment"] = new NodeSize(380f, 250f)
        };

        var layout = AutoLayoutCalculator.ComputeLayout(doc.Package, simulatedGodotSizes);
        var bounds = AutoLayoutCalculator.ComputeNodeBounds(doc.Package, layout, simulatedGodotSizes);

        // Equipment must sit cleanly below the tall Character node with at least VerticalGap separation.
        Assert.True(bounds["cls_equipment"].Y >= bounds["cls_character"].Bottom + AutoLayoutCalculator.VerticalGap - 1f);
        AssertNoPairwiseOverlap(doc.Package, layout, simulatedGodotSizes);
    }

    [Fact]
    public void ComputeLayout_MinimizesCrossingsAcrossInheritanceLevels()
    {
        // Two independent parent->child pairs where subclasses are declared in reversed order.
        var package = new ModelPackage
        {
            Id = "pkg_cross",
            Name = "Cross",
            Classes =
            [
                new ClassDefinition { Id = "cls_base_a", Name = "BaseA", IsAbstract = true },
                new ClassDefinition { Id = "cls_base_b", Name = "BaseB", IsAbstract = true },
                new ClassDefinition { Id = "cls_sub_b", Name = "SubB", BaseClassId = "cls_base_b" },
                new ClassDefinition { Id = "cls_sub_a", Name = "SubA", BaseClassId = "cls_base_a" }
            ]
        };

        var layout = AutoLayoutCalculator.ComputeLayout(package);

        // Regardless of left/right orientation of bases, each child must match its parent's relative X order.
        bool basesOrderedAB = layout.Nodes["cls_base_a"].X < layout.Nodes["cls_base_b"].X;
        bool subsOrderedAB = layout.Nodes["cls_sub_a"].X < layout.Nodes["cls_sub_b"].X;
        Assert.Equal(basesOrderedAB, subsOrderedAB);
        AssertNoPairwiseOverlap(package, layout);
    }

    [Fact]
    public void RecomputeAutoLayout_OnLiveInventoryModel_HasZeroOverlappingNodePairs()
    {
        // Universal layout invariant (does not hardcode class count) verified on inventory.model.json.
        Assert.True(File.Exists(LiveInventoryModelPath), $"Expected model file at '{LiveInventoryModelPath}'.");

        var service = new ModelEditingService();
        service.LoadFromFile(LiveInventoryModelPath);
        service.RecomputeAutoLayout();

        AssertNoPairwiseOverlap(service.Document!.Package, service.Layout!);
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
        AssertNoPairwiseOverlap(package, layout);
    }

    private static void AssertNoPairwiseOverlap(
        ModelPackage package,
        DiagramLayout layout,
        IReadOnlyDictionary<string, NodeSize>? measuredSizes = null)
    {
        var bounds = AutoLayoutCalculator.ComputeNodeBounds(package, layout, measuredSizes);
        var entries = bounds.ToList();

        for (int i = 0; i < entries.Count; i++)
        {
            for (int j = i + 1; j < entries.Count; j++)
            {
                var (idA, rectA) = entries[i];
                var (idB, rectB) = entries[j];
                Assert.False(
                    rectA.Intersects(rectB),
                    $"Nodes '{idA}' ({rectA}) and '{idB}' ({rectB}) overlap after auto-layout.");
            }
        }
    }
}
