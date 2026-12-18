using Modeling.Core.Model;
using Modeling.Edit.Diagram;

namespace Modeling.Edit.Layout;

public static class AutoLayoutCalculator
{
    public const float StartX = 40f;
    public const float StartY = 40f;
    public const float HorizontalGap = 90f;
    public const float VerticalGap = 110f;

    // Conservative GraphNode dimension estimates for Godot 4.8 default UI theme.
    public const float MinNodeWidth = 290f;
    public const float BaseNodeHeight = 76f;
    public const float RowHeight = 30f;
    public const float ApproxCharWidth = 8.6f;
    public const float HorizontalChromePadding = 68f;

    public static NodeSize EstimateNodeSize(DiagramNodeView node)
    {
        ArgumentNullException.ThrowIfNull(node);

        int maxChars = node.DisplayTitle.Length;
        foreach (var row in node.Rows)
        {
            if (row.Label.Length > maxChars)
            {
                maxChars = row.Label.Length;
            }
        }

        float width = MathF.Max(MinNodeWidth, (maxChars * ApproxCharWidth) + HorizontalChromePadding);
        float height = BaseNodeHeight + (node.Rows.Count * RowHeight);
        return new NodeSize(MathF.Ceiling(width), MathF.Ceiling(height));
    }

    public static Dictionary<string, NodeSize> EstimateAllNodeSizes(ModelPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);

        var tempDoc = new ModelDocument { Package = package };
        var emptyLayout = new DiagramLayout();
        var snapshot = DiagramProjection.BuildWithoutLayoutRecalc(tempDoc, emptyLayout);

        var sizes = new Dictionary<string, NodeSize>(StringComparer.Ordinal);
        foreach (var node in snapshot.Nodes)
        {
            sizes[node.ClassId] = EstimateNodeSize(node);
        }

        return sizes;
    }

    public static Dictionary<string, NodeRect> ComputeNodeBounds(
        ModelPackage package,
        DiagramLayout layout,
        IReadOnlyDictionary<string, NodeSize>? measuredSizes = null)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentNullException.ThrowIfNull(layout);

        var sizes = ResolveEffectiveSizes(package, measuredSizes);
        var bounds = new Dictionary<string, NodeRect>(StringComparer.Ordinal);

        foreach (var cls in package.Classes)
        {
            if (string.IsNullOrEmpty(cls.Id))
            {
                continue;
            }

            var pos = layout.Nodes.TryGetValue(cls.Id, out var p)
                ? p
                : new NodePosition(StartX, StartY);
            var size = sizes.TryGetValue(cls.Id, out var s)
                ? s
                : new NodeSize(MinNodeWidth, BaseNodeHeight + (2 * RowHeight));

            bounds[cls.Id] = new NodeRect(pos.X, pos.Y, size.Width, size.Height);
        }

        return bounds;
    }

    public static DiagramLayout ComputeLayout(
        ModelPackage package,
        IReadOnlyDictionary<string, NodeSize>? measuredSizes = null)
    {
        ArgumentNullException.ThrowIfNull(package);

        var layout = new DiagramLayout();
        var classes = package.Classes.Where(c => !string.IsNullOrEmpty(c.Id)).ToList();
        if (classes.Count == 0)
        {
            return layout;
        }

        var sizes = ResolveEffectiveSizes(package, measuredSizes);
        var originalOrder = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < classes.Count; i++)
        {
            originalOrder[classes[i].Id] = i;
        }

        // 1. Assign inheritance levels (top = 0 for base/root classes, subclasses below).
        var classLevel = AssignLevels(package, classes);

        // 2. Group classes into sorted rows by level.
        var levelGroups = classLevel
            .GroupBy(kv => kv.Value)
            .OrderBy(g => g.Key)
            .Select(g => g.Select(kv => kv.Key).OrderBy(id => originalOrder[id]).ToList())
            .ToList();

        // Compact level indices to 0..L-1 in case of gaps.
        var compactLevel = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int lvl = 0; lvl < levelGroups.Count; lvl++)
        {
            foreach (var id in levelGroups[lvl])
            {
                compactLevel[id] = lvl;
            }
        }

        // 3. Collect weighted directed edges for crossing & span minimization.
        var edges = CollectWeightedEdges(package, compactLevel);

        // 4. Order nodes inside each level to minimize edge crossings and wire length.
        OrderLevelsToMinimizeCrossings(levelGroups, compactLevel, edges, originalOrder);

        // 5. Assign vertical Y per level using the tallest node in each level + VerticalGap.
        var levelY = new float[levelGroups.Count];
        float currentY = StartY;
        for (int lvl = 0; lvl < levelGroups.Count; lvl++)
        {
            levelY[lvl] = currentY;
            float maxHeight = 0f;
            foreach (var id in levelGroups[lvl])
            {
                maxHeight = MathF.Max(maxHeight, sizes[id].Height);
            }

            currentY += maxHeight + VerticalGap;
        }

        // 6. Assign horizontal X per level: widest level first, then align adjacent levels over/under neighbors
        // while strictly guaranteeing HorizontalGap between every consecutive pair.
        var xPositions = AssignHorizontalPositions(levelGroups, compactLevel, edges, sizes);

        for (int lvl = 0; lvl < levelGroups.Count; lvl++)
        {
            foreach (var id in levelGroups[lvl])
            {
                layout.Nodes[id] = new NodePosition(MathF.Round(xPositions[id]), MathF.Round(levelY[lvl]));
            }
        }

        return layout;
    }

    public static DiagramLayout EnsurePositions(
        ModelPackage package,
        DiagramLayout? existingLayout,
        IReadOnlyDictionary<string, NodeSize>? measuredSizes = null)
    {
        ArgumentNullException.ThrowIfNull(package);

        var computed = ComputeLayout(package, measuredSizes);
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

    private static Dictionary<string, NodeSize> ResolveEffectiveSizes(
        ModelPackage package,
        IReadOnlyDictionary<string, NodeSize>? measuredSizes)
    {
        var estimated = EstimateAllNodeSizes(package);
        if (measuredSizes is null || measuredSizes.Count == 0)
        {
            return estimated;
        }

        var effective = new Dictionary<string, NodeSize>(estimated, StringComparer.Ordinal);
        foreach (var (classId, measured) in measuredSizes)
        {
            if (effective.TryGetValue(classId, out var est))
            {
                effective[classId] = new NodeSize(
                    MathF.Max(est.Width, measured.Width),
                    MathF.Max(est.Height, measured.Height));
            }
            else
            {
                effective[classId] = new NodeSize(
                    MathF.Max(MinNodeWidth, measured.Width),
                    MathF.Max(BaseNodeHeight, measured.Height));
            }
        }

        return effective;
    }

    private static Dictionary<string, int> AssignLevels(ModelPackage package, List<ClassDefinition> classes)
    {
        var levels = new Dictionary<string, int>(StringComparer.Ordinal);

        // Non-marker classes: level = number of ancestors (0 = root/base, 1 = direct subclass, ...).
        foreach (var cls in classes)
        {
            if (!cls.IsMarker)
            {
                levels[cls.Id] = package.GetAncestors(cls.Id).Count;
            }
        }

        // Marker classes: place directly above their primary target (targetLevel - 1, min 0)
        // so marker arrows stay short and top-to-bottom.
        foreach (var cls in classes)
        {
            if (!cls.IsMarker)
            {
                continue;
            }

            int markerLevel = 0;
            if (cls.ApplicableToClassIds is not null)
            {
                var targetLevels = cls.ApplicableToClassIds
                    .Where(id => levels.ContainsKey(id))
                    .Select(id => levels[id])
                    .ToList();

                if (targetLevels.Count > 0)
                {
                    markerLevel = Math.Max(0, targetLevels.Min() - 1);
                }
            }

            levels[cls.Id] = markerLevel;
        }

        return levels;
    }

    private sealed record LayoutEdge(string FromId, string ToId, float Weight);

    private static List<LayoutEdge> CollectWeightedEdges(
        ModelPackage package,
        Dictionary<string, int> classLevel)
    {
        var edges = new List<LayoutEdge>();

        foreach (var cls in package.Classes)
        {
            if (string.IsNullOrEmpty(cls.Id) || !classLevel.ContainsKey(cls.Id))
            {
                continue;
            }

            if (!string.IsNullOrEmpty(cls.BaseClassId) &&
                !string.Equals(cls.BaseClassId, cls.Id, StringComparison.Ordinal) &&
                classLevel.ContainsKey(cls.BaseClassId))
            {
                edges.Add(new LayoutEdge(cls.BaseClassId, cls.Id, Weight: 3.0f));
            }

            foreach (var reference in cls.References)
            {
                if (!string.IsNullOrEmpty(reference.TargetClassId) &&
                    !string.Equals(reference.TargetClassId, cls.Id, StringComparison.Ordinal) &&
                    classLevel.ContainsKey(reference.TargetClassId))
                {
                    edges.Add(new LayoutEdge(cls.Id, reference.TargetClassId, Weight: 1.0f));
                }
            }

            if (cls.IsMarker && cls.ApplicableToClassIds is not null)
            {
                foreach (var targetId in cls.ApplicableToClassIds)
                {
                    if (!string.Equals(targetId, cls.Id, StringComparison.Ordinal) &&
                        classLevel.ContainsKey(targetId))
                    {
                        edges.Add(new LayoutEdge(cls.Id, targetId, Weight: 2.0f));
                    }
                }
            }
        }

        return edges;
    }

    private static void OrderLevelsToMinimizeCrossings(
        List<List<string>> levelGroups,
        Dictionary<string, int> classLevel,
        List<LayoutEdge> edges,
        Dictionary<string, int> originalOrder)
    {
        // Two full top-down + bottom-up sweeps converge cleanly on small and medium class diagrams.
        for (int sweep = 0; sweep < 2; sweep++)
        {
            for (int lvl = 0; lvl < levelGroups.Count; lvl++)
            {
                OptimizeSingleLevelOrder(levelGroups, lvl, classLevel, edges, originalOrder);
            }

            for (int lvl = levelGroups.Count - 1; lvl >= 0; lvl--)
            {
                OptimizeSingleLevelOrder(levelGroups, lvl, classLevel, edges, originalOrder);
            }
        }
    }

    private static void OptimizeSingleLevelOrder(
        List<List<string>> levelGroups,
        int targetLevel,
        Dictionary<string, int> classLevel,
        List<LayoutEdge> edges,
        Dictionary<string, int> originalOrder)
    {
        var nodes = levelGroups[targetLevel];
        if (nodes.Count <= 1)
        {
            return;
        }

        var currentIndex = BuildIndexMap(levelGroups);

        // Exact search for levels up to 7 nodes (<= 5040 permutations); fast barycenter + local swap otherwise.
        if (nodes.Count <= 7)
        {
            List<string>? bestOrder = null;
            double bestCost = double.PositiveInfinity;

            foreach (var perm in GetPermutations(nodes))
            {
                for (int i = 0; i < perm.Count; i++)
                {
                    currentIndex[perm[i]] = i;
                }

                double cost = EvaluateLevelCost(targetLevel, perm, currentIndex, classLevel, edges, originalOrder);
                if (cost < bestCost - 1e-6)
                {
                    bestCost = cost;
                    bestOrder = new List<string>(perm);
                }
            }

            if (bestOrder is not null)
            {
                levelGroups[targetLevel] = bestOrder;
            }
        }
        else
        {
            // Barycenter heuristic followed by adjacent-swap refinement.
            var barycenters = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var id in nodes)
            {
                double sum = 0;
                double weightSum = 0;
                foreach (var edge in edges)
                {
                    if (edge.FromId == id && classLevel[edge.ToId] != targetLevel)
                    {
                        sum += currentIndex[edge.ToId] * edge.Weight;
                        weightSum += edge.Weight;
                    }
                    else if (edge.ToId == id && classLevel[edge.FromId] != targetLevel)
                    {
                        sum += currentIndex[edge.FromId] * edge.Weight;
                        weightSum += edge.Weight;
                    }
                }

                barycenters[id] = weightSum > 0 ? sum / weightSum : currentIndex[id];
            }

            var ordered = nodes
                .OrderBy(id => barycenters[id])
                .ThenBy(id => originalOrder[id])
                .ToList();

            bool improved = true;
            while (improved)
            {
                improved = false;
                for (int i = 0; i < ordered.Count; i++)
                {
                    currentIndex[ordered[i]] = i;
                }

                double baseCost = EvaluateLevelCost(targetLevel, ordered, currentIndex, classLevel, edges, originalOrder);
                for (int i = 0; i < ordered.Count - 1; i++)
                {
                    (ordered[i], ordered[i + 1]) = (ordered[i + 1], ordered[i]);
                    currentIndex[ordered[i]] = i;
                    currentIndex[ordered[i + 1]] = i + 1;

                    double swappedCost = EvaluateLevelCost(targetLevel, ordered, currentIndex, classLevel, edges, originalOrder);
                    if (swappedCost < baseCost - 1e-6)
                    {
                        baseCost = swappedCost;
                        improved = true;
                    }
                    else
                    {
                        (ordered[i], ordered[i + 1]) = (ordered[i + 1], ordered[i]);
                        currentIndex[ordered[i]] = i;
                        currentIndex[ordered[i + 1]] = i + 1;
                    }
                }
            }

            levelGroups[targetLevel] = ordered;
        }
    }

    private static double EvaluateLevelCost(
        int targetLevel,
        List<string> orderedNodes,
        Dictionary<string, int> indexMap,
        Dictionary<string, int> classLevel,
        List<LayoutEdge> edges,
        Dictionary<string, int> originalOrder)
    {
        // Collect edges connecting targetLevel to any other level (split by upper/lower).
        var upperEdges = new List<(int TargetIdx, int OtherIdx, float Weight)>();
        var lowerEdges = new List<(int TargetIdx, int OtherIdx, float Weight)>();
        double spanCost = 0;
        double backwardFlowCost = 0;

        foreach (var edge in edges)
        {
            int fromLvl = classLevel[edge.FromId];
            int toLvl = classLevel[edge.ToId];
            int fromIdx = indexMap[edge.FromId];
            int toIdx = indexMap[edge.ToId];

            if (fromLvl == targetLevel && toLvl == targetLevel)
            {
                // Same-level edges: reward adjacency and left-to-right flow (right-out -> left-in).
                int dist = Math.Abs(fromIdx - toIdx);
                spanCost += edge.Weight * (dist * dist);
                if (fromIdx > toIdx)
                {
                    backwardFlowCost += edge.Weight * 0.35;
                }
            }
            else if (fromLvl == targetLevel)
            {
                spanCost += edge.Weight * Math.Abs(fromIdx - toIdx) * 0.5;
                if (toLvl < targetLevel)
                {
                    upperEdges.Add((fromIdx, toIdx, edge.Weight));
                }
                else
                {
                    lowerEdges.Add((fromIdx, toIdx, edge.Weight));
                }
            }
            else if (toLvl == targetLevel)
            {
                spanCost += edge.Weight * Math.Abs(fromIdx - toIdx) * 0.5;
                if (fromLvl < targetLevel)
                {
                    upperEdges.Add((toIdx, fromIdx, edge.Weight));
                }
                else
                {
                    lowerEdges.Add((toIdx, fromIdx, edge.Weight));
                }
            }
        }

        double crossings = CountCrossings(upperEdges) + CountCrossings(lowerEdges);

        // Tiny deterministic tie-breaker favoring original declaration order.
        double tieBreaker = 0;
        for (int i = 0; i < orderedNodes.Count; i++)
        {
            tieBreaker += Math.Abs(i - originalOrder[orderedNodes[i]]) * 0.0001;
        }

        return (crossings * 100.0) + (spanCost * 2.0) + backwardFlowCost + tieBreaker;
    }

    private static double CountCrossings(List<(int A, int B, float Weight)> edges)
    {
        double count = 0;
        for (int i = 0; i < edges.Count; i++)
        {
            for (int j = i + 1; j < edges.Count; j++)
            {
                bool crosses = (edges[i].A < edges[j].A && edges[i].B > edges[j].B) ||
                               (edges[i].A > edges[j].A && edges[i].B < edges[j].B);
                if (crosses)
                {
                    count += MathF.Min(edges[i].Weight, edges[j].Weight);
                }
            }
        }

        return count;
    }

    private static Dictionary<string, float> AssignHorizontalPositions(
        List<List<string>> levelGroups,
        Dictionary<string, int> classLevel,
        List<LayoutEdge> edges,
        Dictionary<string, NodeSize> sizes)
    {
        var xPositions = new Dictionary<string, float>(StringComparer.Ordinal);
        var levelWidths = new float[levelGroups.Count];

        int widestLevel = 0;
        float maxLevelWidth = -1f;
        for (int lvl = 0; lvl < levelGroups.Count; lvl++)
        {
            float totalWidth = 0f;
            var group = levelGroups[lvl];
            for (int i = 0; i < group.Count; i++)
            {
                totalWidth += sizes[group[i]].Width;
                if (i > 0)
                {
                    totalWidth += HorizontalGap;
                }
            }

            levelWidths[lvl] = totalWidth;
            if (totalWidth > maxLevelWidth)
            {
                maxLevelWidth = totalWidth;
                widestLevel = lvl;
            }
        }

        // Lay out widest level tightly starting at StartX.
        PlaceLevelSequential(levelGroups[widestLevel], StartX, sizes, xPositions);

        // Place levels above widestLevel (bottom-up).
        for (int lvl = widestLevel - 1; lvl >= 0; lvl--)
        {
            PlaceLevelAlignedToNeighbors(levelGroups[lvl], lvl, maxLevelWidth, classLevel, edges, sizes, xPositions);
        }

        // Place levels below widestLevel (top-down).
        for (int lvl = widestLevel + 1; lvl < levelGroups.Count; lvl++)
        {
            PlaceLevelAlignedToNeighbors(levelGroups[lvl], lvl, maxLevelWidth, classLevel, edges, sizes, xPositions);
        }

        return xPositions;
    }

    private static void PlaceLevelSequential(
        List<string> group,
        float startX,
        Dictionary<string, NodeSize> sizes,
        Dictionary<string, float> xPositions)
    {
        float cursor = startX;
        foreach (var id in group)
        {
            xPositions[id] = cursor;
            cursor += sizes[id].Width + HorizontalGap;
        }
    }

    private static void PlaceLevelAlignedToNeighbors(
        List<string> group,
        int level,
        float maxLevelWidth,
        Dictionary<string, int> classLevel,
        List<LayoutEdge> edges,
        Dictionary<string, NodeSize> sizes,
        Dictionary<string, float> xPositions)
    {
        var desiredX = new float[group.Count];
        float defaultCenter = StartX + (maxLevelWidth * 0.5f);

        for (int i = 0; i < group.Count; i++)
        {
            string id = group[i];
            float weightedCenterSum = 0f;
            float weightSum = 0f;

            foreach (var edge in edges)
            {
                string? neighborId = null;
                if (edge.FromId == id && classLevel[edge.ToId] != level && xPositions.ContainsKey(edge.ToId))
                {
                    neighborId = edge.ToId;
                }
                else if (edge.ToId == id && classLevel[edge.FromId] != level && xPositions.ContainsKey(edge.FromId))
                {
                    neighborId = edge.FromId;
                }

                if (neighborId is not null)
                {
                    float neighborCenter = xPositions[neighborId] + (sizes[neighborId].Width * 0.5f);
                    weightedCenterSum += neighborCenter * edge.Weight;
                    weightSum += edge.Weight;
                }
            }

            float targetCenter = weightSum > 0f ? weightedCenterSum / weightSum : defaultCenter;
            desiredX[i] = MathF.Max(StartX, targetCenter - (sizes[id].Width * 0.5f));
        }

        // Collision-free forward pass: guarantee HorizontalGap between every consecutive node.
        for (int i = 1; i < group.Count; i++)
        {
            float minAllowed = desiredX[i - 1] + sizes[group[i - 1]].Width + HorizontalGap;
            if (desiredX[i] < minAllowed)
            {
                desiredX[i] = minAllowed;
            }
        }

        for (int i = 0; i < group.Count; i++)
        {
            xPositions[group[i]] = desiredX[i];
        }
    }

    private static Dictionary<string, int> BuildIndexMap(List<List<string>> levelGroups)
    {
        var map = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var group in levelGroups)
        {
            for (int i = 0; i < group.Count; i++)
            {
                map[group[i]] = i;
            }
        }

        return map;
    }

    private static IEnumerable<List<string>> GetPermutations(List<string> items)
    {
        var copy = new List<string>(items);
        return PermuteRecursive(copy, 0);
    }

    private static IEnumerable<List<string>> PermuteRecursive(List<string> items, int start)
    {
        if (start == items.Count - 1)
        {
            yield return new List<string>(items);
            yield break;
        }

        for (int i = start; i < items.Count; i++)
        {
            (items[start], items[i]) = (items[i], items[start]);
            foreach (var perm in PermuteRecursive(items, start + 1))
            {
                yield return perm;
            }

            (items[start], items[i]) = (items[i], items[start]);
        }
    }
}
