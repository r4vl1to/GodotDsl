using Modeling.Edit.Layout;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class ModelEditingServiceStageATests
{
    private static string FrozenFixturePath =>
        Path.Combine(AppContext.BaseDirectory, "Fixtures", "inventory-model-v0.json");

    [Fact]
    public void LoadFromFile_WithoutSiblingLayout_ComputesAutoLayoutAndRaisesChanged()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_edit_stagea_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            string tempModelPath = Path.Combine(tempDir, "inventory.model.json");
            File.Copy(FrozenFixturePath, tempModelPath);

            var service = new ModelEditingService();
            int changedCount = 0;
            service.Changed += () => changedCount++;

            service.LoadFromFile(tempModelPath);

            Assert.True(service.IsLoaded);
            Assert.False(service.IsDirty);
            Assert.Equal(1, changedCount);
            Assert.Equal(Path.GetFullPath(tempModelPath), service.ModelPath);
            Assert.Equal(Path.Combine(tempDir, "inventory.layout.json"), service.LayoutPath);

            var snapshot = service.BuildDiagramProjection();
            Assert.Equal(6, snapshot.Nodes.Count);
            Assert.NotEmpty(snapshot.Edges);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void LoadFromFile_WithSiblingLayout_PreservesSavedPositions_AndRecomputeAutoLayoutResetsThem()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_edit_stagea_{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(tempDir);
            string tempModelPath = Path.Combine(tempDir, "inventory.model.json");
            string tempLayoutPath = Path.Combine(tempDir, "inventory.layout.json");
            File.Copy(FrozenFixturePath, tempModelPath);

            var customLayout = new DiagramLayout();
            customLayout.Nodes["cls_character"] = new NodePosition(777f, 888f);
            LayoutSerializer.SaveToFile(customLayout, tempLayoutPath);

            var service = new ModelEditingService();
            service.LoadFromFile(tempModelPath);

            var initialSnapshot = service.BuildDiagramProjection();
            var charNode = initialSnapshot.Nodes.Single(n => n.ClassId == "cls_character");
            Assert.Equal(new NodePosition(777f, 888f), charNode.Position);

            int changedCount = 0;
            service.Changed += () => changedCount++;
            service.RecomputeAutoLayout();

            Assert.Equal(1, changedCount);
            var resetSnapshot = service.BuildDiagramProjection();
            var resetCharNode = resetSnapshot.Nodes.Single(n => n.ClassId == "cls_character");
            Assert.NotEqual(new NodePosition(777f, 888f), resetCharNode.Position);
        }
        finally
        {
            if (Directory.Exists(tempDir))
            {
                Directory.Delete(tempDir, recursive: true);
            }
        }
    }

    [Fact]
    public void OperationsBeforeLoad_ThrowInvalidOperationException()
    {
        var service = new ModelEditingService();

        Assert.False(service.IsLoaded);
        Assert.Throws<InvalidOperationException>(() => service.BuildDiagramProjection());
        Assert.Throws<InvalidOperationException>(() => service.RecomputeAutoLayout());
    }
}
