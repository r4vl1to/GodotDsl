using Modeling.Core.Model;

namespace Modeling.Edit.Layout;

public static class AutoLayoutCalculator
{
    public const float StartX = 40f;
    public const float StartY = 40f;
    public const float HorizontalSpacing = 420f;
    public const float VerticalSpacing = 290f;

    public static DiagramLayout ComputeLayout(ModelPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);

        var layout = new DiagramLayout();
        var columns = new Dictionary<int, List<ClassDefinition>>();

        foreach (var cls in package.Classes)
        {
            if (string.IsNullOrEmpty(cls.Id))
            {
                continue;
            }

            // Place non-marker classes left-to-right by inheritance depth so Base -> Subclass flows naturally.
            // Place marker classes in column 0 below root classes so Marker -> Target flows left-to-right.
            int column = cls.IsMarker ? 0 : package.GetAncestors(cls.Id).Count;
            if (!columns.TryGetValue(column, out var list))
            {
                list = [];
                columns[column] = list;
            }

            list.Add(cls);
        }

        // Keep root classes before marker classes inside column 0.
        if (columns.TryGetValue(0, out var col0))
        {
            var orderedCol0 = col0
                .Where(c => !c.IsMarker)
                .Concat(col0.Where(c => c.IsMarker))
                .ToList();
            columns[0] = orderedCol0;
        }

        foreach (var (columnIndex, classesInColumn) in columns.OrderBy(kv => kv.Key))
        {
            float x = StartX + (columnIndex * HorizontalSpacing);
            for (int rowIndex = 0; rowIndex < classesInColumn.Count; rowIndex++)
            {
                float y = StartY + (rowIndex * VerticalSpacing);
                layout.Nodes[classesInColumn[rowIndex].Id] = new NodePosition(x, y);
            }
        }

        return layout;
    }

    public static DiagramLayout EnsurePositions(ModelPackage package, DiagramLayout? existingLayout)
    {
        ArgumentNullException.ThrowIfNull(package);

        var computed = ComputeLayout(package);
        if (existingLayout is null)
        {
            return computed;
        }

        var merged = new DiagramLayout { SchemaVersion = DiagramLayout.CurrentSchemaVersion };
        foreach (var cls in package.Classes)
        {
            if (string.IsNullOrEmpty(cls.Id))
            {
                continue;
            }

            if (existingLayout.Nodes.TryGetValue(cls.Id, out var savedPosition))
            {
                merged.Nodes[cls.Id] = savedPosition;
            }
            else if (computed.Nodes.TryGetValue(cls.Id, out var computedPosition))
            {
                merged.Nodes[cls.Id] = computedPosition;
            }
        }

        return merged;
    }
}
