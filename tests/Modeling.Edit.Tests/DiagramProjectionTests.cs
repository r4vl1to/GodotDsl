using Modeling.Core.Model;
using Modeling.Core.Serialization;
using Modeling.Edit.Diagram;
using Modeling.Edit.Layout;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class DiagramProjectionTests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    [Fact]
    public void Build_ProjectsFrozenFixtureNodesEdgesAndValidPortIndices()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var layout = AutoLayoutCalculator.ComputeLayout(doc.Package);

        var snapshot = DiagramProjection.Build(doc, layout);

        Assert.Equal("Inventory", snapshot.PackageName);
        Assert.Equal(6, snapshot.Nodes.Count);

        var nodesById = snapshot.Nodes.ToDictionary(n => n.ClassId, StringComparer.Ordinal);
        Assert.Equal("NamedEntity [Abstracta]", nodesById["cls_named_entity"].DisplayTitle);
        Assert.Equal("QuestBound [Marcadora]", nodesById["cls_quest_bound"].DisplayTitle);
        Assert.Equal("Character", nodesById["cls_character"].DisplayTitle);

        // Inheritance edges (Base -> Subclass) on dedicated port 0 -> 0
        var inheritanceEdges = snapshot.Edges.Where(e => e.Kind == DiagramEdgeKind.Inheritance).ToList();
        Assert.Equal(4, inheritanceEdges.Count);
        Assert.Contains(inheritanceEdges, e => e.FromClassId == "cls_named_entity" && e.ToClassId == "cls_guild");
        Assert.Contains(inheritanceEdges, e => e.FromClassId == "cls_named_entity" && e.ToClassId == "cls_character");
        Assert.Contains(inheritanceEdges, e => e.FromClassId == "cls_named_entity" && e.ToClassId == "cls_item");
        Assert.Contains(inheritanceEdges, e => e.FromClassId == "cls_item" && e.ToClassId == "cls_equipment");
        Assert.All(inheritanceEdges, e =>
        {
            Assert.Equal(DiagramProjection.InheritanceOutputPort, e.FromPort);
            Assert.Equal(DiagramProjection.InheritanceInputPort, e.ToPort);
        });

        // Reference edge kinds are clearly distinguishable
        Assert.Contains(snapshot.Edges, e =>
            e.Kind == DiagramEdgeKind.Reference &&
            e.FromClassId == "cls_character" &&
            e.ToClassId == "cls_guild" &&
            e.ElementId == "ref_character_guild");
        Assert.Contains(snapshot.Edges, e =>
            e.Kind == DiagramEdgeKind.ContainmentReference &&
            e.FromClassId == "cls_character" &&
            e.ToClassId == "cls_item" &&
            e.ElementId == "ref_character_backpack_items");
        Assert.Contains(snapshot.Edges, e =>
            e.Kind == DiagramEdgeKind.ContainmentReference &&
            e.FromClassId == "cls_character" &&
            e.ToClassId == "cls_item" &&
            e.ElementId == "ref_character_bank_items");
        Assert.Contains(snapshot.Edges, e =>
            e.Kind == DiagramEdgeKind.DerivedReference &&
            e.FromClassId == "cls_guild" &&
            e.ToClassId == "cls_character" &&
            e.ElementId == "ref_guild_members");
        Assert.Contains(snapshot.Edges, e =>
            e.Kind == DiagramEdgeKind.MarkerAppliesTo &&
            e.FromClassId == "cls_quest_bound" &&
            e.ToClassId == "cls_character");

        // Every edge port index MUST correspond to an actual enabled port on the source/target node rows.
        foreach (var edge in snapshot.Edges)
        {
            Assert.True(nodesById.TryGetValue(edge.FromClassId, out var fromNode));
            Assert.True(nodesById.TryGetValue(edge.ToClassId, out var toNode));

            Assert.Contains(fromNode.Rows, r => r.HasRightPort && r.RightPortIndex == edge.FromPort);
            Assert.Contains(toNode.Rows, r => r.HasLeftPort && r.LeftPortIndex == edge.ToPort);
        }

        // Attribute and ValueRelation summaries are readable
        var itemRows = nodesById["cls_item"].Rows;
        Assert.Contains(itemRows, r => r.Kind == DiagramRowKind.Attribute && r.Label.Contains("Rarity : ItemRarity = Common"));

        var charRows = nodesById["cls_character"].Rows;
        Assert.Contains(charRows, r => r.Kind == DiagramRowKind.ValueRelation && r.Label.Contains("InventoryStacks"));
    }

    [Fact]
    public void Build_SkipsDanglingTargetsWithoutThrowing()
    {
        var doc = new ModelDocument
        {
            Package = new ModelPackage
            {
                Id = "pkg_broken",
                Name = "Broken",
                Classes =
                [
                    new ClassDefinition
                    {
                        Id = "cls_only",
                        Name = "Only",
                        BaseClassId = "cls_missing_base",
                        References =
                        [
                            new ReferenceDefinition
                            {
                                Id = "ref_dangling",
                                Name = "Ghost",
                                TargetClassId = "cls_missing_target",
                                Cardinality = ReferenceCardinality.ZeroOrOne
                            }
                        ]
                    }
                ]
            }
        };

        var snapshot = DiagramProjection.Build(doc, new DiagramLayout());

        Assert.Single(snapshot.Nodes);
        Assert.Empty(snapshot.Edges);
    }
}
