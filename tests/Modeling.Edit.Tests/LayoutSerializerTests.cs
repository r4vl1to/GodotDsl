using System.Text.Json;
using Modeling.Edit.Layout;
using Xunit;

namespace Modeling.Edit.Tests;

public sealed class LayoutSerializerTests
{
    [Theory]
    [InlineData("/tmp/models/inventory.model.json", "/tmp/models/inventory.layout.json")]
    [InlineData("inventory.MODEL.JSON", "inventory.layout.json")]
    [InlineData("foo.json", "foo.layout.json")]
    public void GetDefaultLayoutPath_MapsModelPathToSiblingLayoutPath(string modelPath, string expected)
    {
        var actual = LayoutSerializer.GetDefaultLayoutPath(modelPath);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void Serialize_IsDeterministic_WithSortedKeys_SchemaVersion_AndLfOnly()
    {
        var layout = new DiagramLayout();
        layout.Nodes["cls_z"] = new NodePosition(300f, 120f);
        layout.Nodes["cls_a"] = new NodePosition(40f, 40f);

        string json = LayoutSerializer.Serialize(layout);

        Assert.DoesNotContain("\r", json);
        Assert.EndsWith("\n", json);
        Assert.Contains("\"schemaVersion\": 1", json);

        int indexA = json.IndexOf("\"cls_a\"", StringComparison.Ordinal);
        int indexZ = json.IndexOf("\"cls_z\"", StringComparison.Ordinal);
        Assert.True(indexA > 0 && indexZ > indexA, "Node keys should be serialized in deterministic sorted order.");
    }

    [Fact]
    public void SaveAndLoad_RoundtripsPositionsWithoutLoss()
    {
        string tempDir = Path.Combine(Path.GetTempPath(), $"godotdsl_layout_test_{Guid.NewGuid():N}");
        try
        {
            string layoutPath = Path.Combine(tempDir, "sample.layout.json");
            var original = new DiagramLayout();
            original.Nodes["cls_named_entity"] = new NodePosition(40f, 40f);
            original.Nodes["cls_character"] = new NodePosition(460f, 330f);

            LayoutSerializer.SaveToFile(original, layoutPath);
            var loaded = LayoutSerializer.LoadFromFile(layoutPath);

            Assert.Equal(DiagramLayout.CurrentSchemaVersion, loaded.SchemaVersion);
            Assert.Equal(2, loaded.Nodes.Count);
            Assert.Equal(new NodePosition(40f, 40f), loaded.Nodes["cls_named_entity"]);
            Assert.Equal(new NodePosition(460f, 330f), loaded.Nodes["cls_character"]);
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
    public void Deserialize_RejectsUnsupportedSchemaVersion()
    {
        const string json = """
            {
              "schemaVersion": 99,
              "nodes": {}
            }
            """;

        var ex = Assert.Throws<InvalidDataException>(() => LayoutSerializer.Deserialize(json));
        Assert.Contains("schemaVersion", ex.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Deserialize_RejectsUnknownProperties()
    {
        const string json = """
            {
              "schemaVersion": 1,
              "nodes": {},
              "unexpected": true
            }
            """;

        Assert.Throws<JsonException>(() => LayoutSerializer.Deserialize(json));
    }
}
