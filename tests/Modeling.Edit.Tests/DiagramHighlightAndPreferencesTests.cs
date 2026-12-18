using Modeling.Core.Serialization;
using Modeling.Edit.Diagram;
using Modeling.Edit.Layout;
using Modeling.Edit.Preferences;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class DiagramHighlightAndPreferencesTests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    [Fact]
    public void Compute_WithNoSelection_HighlightsAllEdgesAndDimsNone()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var snapshot = DiagramProjection.Build(doc, AutoLayoutCalculator.ComputeLayout(doc.Package));

        var state = DiagramHighlighter.Compute(snapshot, selectedClassId: null);

        Assert.False(state.HasSelection);
        Assert.Equal(snapshot.Edges.Count, state.HighlightedEdgeIds.Count);
        Assert.Empty(state.DimmedEdgeIds);
    }

    [Fact]
    public void Compute_WithSelectedClass_HighlightsOnlyIncidentEdges_AndDimsAllOthers()
    {
        var doc = ModelSerializer.LoadFromFile(FrozenFixturePath);
        var snapshot = DiagramProjection.Build(doc, AutoLayoutCalculator.ComputeLayout(doc.Package));

        var state = DiagramHighlighter.Compute(snapshot, selectedClassId: "cls_guild");

        Assert.True(state.HasSelection);

        // Guild connects to NamedEntity (inheritance) and Character (Members, Character.Guild).
        Assert.True(state.IsEdgeHighlighted("inh:cls_named_entity->cls_guild"));
        Assert.True(state.IsEdgeHighlighted("ref:ref_guild_members"));
        Assert.True(state.IsEdgeHighlighted("ref:ref_character_guild"));

        // Unrelated edges (e.g. Item -> Equipment, Character -> Item, QuestBound -> Character) must be dimmed.
        Assert.True(state.IsEdgeDimmed("inh:cls_item->cls_equipment"));
        Assert.True(state.IsEdgeDimmed("ref:ref_character_backpack_items"));
        Assert.True(state.IsEdgeDimmed("mkr:cls_quest_bound->cls_character"));

        Assert.Equal(snapshot.Edges.Count, state.HighlightedEdgeIds.Count + state.DimmedEdgeIds.Count);
        Assert.Contains("cls_guild", state.RelatedClassIds);
        Assert.Contains("cls_named_entity", state.RelatedClassIds);
        Assert.Contains("cls_character", state.RelatedClassIds);
        Assert.DoesNotContain("cls_equipment", state.RelatedClassIds);
    }

    [Fact]
    public void EditorPreferencesStore_PersistsLastOpenedDirectory_AndFallsBackWhenMissing()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_prefs_{Guid.NewGuid():N}");
        string lastDir = Path.Combine(tempDir, "my_models");
        string samplesDir = Path.Combine(tempDir, "samples");
        string rootDir = tempDir;
        string prefsPath = Path.Combine(tempDir, "editor_preferences.json");

        try
        {
            Directory.CreateDirectory(lastDir);
            Directory.CreateDirectory(samplesDir);

            // Missing prefs file returns empty cleanly.
            var initial = EditorPreferencesStore.LoadOrDefault(prefsPath);
            Assert.Null(initial.LastOpenedDirectory);
            Assert.Equal(samplesDir, EditorPreferencesStore.ResolveInitialDirectory(initial.LastOpenedDirectory, samplesDir, rootDir));

            // Save and reload last opened directory.
            initial.LastOpenedDirectory = lastDir;
            EditorPreferencesStore.Save(prefsPath, initial);

            var reloaded = EditorPreferencesStore.LoadOrDefault(prefsPath);
            Assert.Equal(lastDir, reloaded.LastOpenedDirectory);
            Assert.Equal(lastDir, EditorPreferencesStore.ResolveInitialDirectory(reloaded.LastOpenedDirectory, samplesDir, rootDir));

            // If last directory disappears, gracefully falls back to samplesDir.
            Directory.Delete(lastDir);
            Assert.Equal(samplesDir, EditorPreferencesStore.ResolveInitialDirectory(reloaded.LastOpenedDirectory, samplesDir, rootDir));
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }
}
