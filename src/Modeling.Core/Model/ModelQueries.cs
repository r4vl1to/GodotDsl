namespace Modeling.Core.Model;

public static class ModelQueries
{
    public static ClassDefinition? FindClass(this ModelPackage package, string classId)
    {
        ArgumentNullException.ThrowIfNull(package);
        return package.Classes.FirstOrDefault(c => string.Equals(c.Id, classId, StringComparison.Ordinal));
    }

    public static IReadOnlyList<ClassDefinition> GetAncestors(this ModelPackage package, string classId)
    {
        ArgumentNullException.ThrowIfNull(package);
        var byId = BuildClassMap(package);
        var result = new List<ClassDefinition>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { classId };

        if (!byId.TryGetValue(classId, out var current))
        {
            return result;
        }

        while (!string.IsNullOrEmpty(current.BaseClassId) && byId.TryGetValue(current.BaseClassId, out var parent))
        {
            if (!visited.Add(parent.Id))
            {
                break;
            }

            result.Add(parent);
            current = parent;
        }

        return result;
    }

    public static bool IsSameOrSubclassOf(this ModelPackage package, string classId, string potentialBaseClassId)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (string.Equals(classId, potentialBaseClassId, StringComparison.Ordinal))
        {
            return package.FindClass(classId) is not null;
        }

        foreach (var ancestor in package.GetAncestors(classId))
        {
            if (string.Equals(ancestor.Id, potentialBaseClassId, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    public static IReadOnlyList<ClassDefinition> GetSubclasses(this ModelPackage package, string baseClassId, bool includeSelf = false)
    {
        ArgumentNullException.ThrowIfNull(package);
        var result = new List<ClassDefinition>();
        foreach (var cls in package.Classes)
        {
            if (cls.IsMarker)
            {
                continue;
            }

            if (string.Equals(cls.Id, baseClassId, StringComparison.Ordinal))
            {
                if (includeSelf)
                {
                    result.Add(cls);
                }

                continue;
            }

            if (package.IsSameOrSubclassOf(cls.Id, baseClassId))
            {
                result.Add(cls);
            }
        }

        return result;
    }

    public static IReadOnlyList<AttributeDefinition> GetEffectiveAttributes(this ModelPackage package, string classId)
    {
        ArgumentNullException.ThrowIfNull(package);
        var target = package.FindClass(classId);
        if (target is null)
        {
            return [];
        }

        var chain = new List<ClassDefinition>(package.GetAncestors(classId));
        chain.Reverse();
        chain.Add(target);

        var result = new List<AttributeDefinition>();
        foreach (var cls in chain)
        {
            result.AddRange(cls.Attributes);
        }

        return result;
    }

    public static IReadOnlyList<ComponentGroupDefinition> GetEffectiveComponentGroups(this ModelPackage package, string classId)
    {
        ArgumentNullException.ThrowIfNull(package);
        var target = package.FindClass(classId);
        if (target is null)
        {
            return [];
        }

        var chain = new List<ClassDefinition>(package.GetAncestors(classId));
        chain.Reverse();
        chain.Add(target);

        var result = new List<ComponentGroupDefinition>();
        foreach (var cls in chain)
        {
            result.AddRange(cls.ComponentGroups);
        }

        return result;
    }

    /// <summary>
    /// Determines whether a marker class applies to <paramref name="targetClassId"/>.
    /// Per M2 rules, every class listed in <see cref="ClassDefinition.ApplicableToClassIds"/>
    /// automatically includes all of its subclasses.
    /// </summary>
    public static bool IsMarkerApplicableTo(this ModelPackage package, string markerClassId, string targetClassId)
    {
        ArgumentNullException.ThrowIfNull(package);
        var marker = package.FindClass(markerClassId);
        var target = package.FindClass(targetClassId);
        if (marker is null || !marker.IsMarker || target is null || target.IsMarker)
        {
            return false;
        }

        if (marker.ApplicableToClassIds is null || marker.ApplicableToClassIds.Count == 0)
        {
            return false;
        }

        foreach (var applicableId in marker.ApplicableToClassIds)
        {
            if (package.IsSameOrSubclassOf(targetClassId, applicableId))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Returns all non-marker classes (including subclasses) to which the specified marker applies.
    /// </summary>
    public static IReadOnlyList<ClassDefinition> GetApplicableClasses(this ModelPackage package, string markerClassId)
    {
        ArgumentNullException.ThrowIfNull(package);
        var marker = package.FindClass(markerClassId);
        if (marker is null || !marker.IsMarker || marker.ApplicableToClassIds is null)
        {
            return [];
        }

        var result = new List<ClassDefinition>();
        foreach (var cls in package.Classes)
        {
            if (!cls.IsMarker && package.IsMarkerApplicableTo(markerClassId, cls.Id))
            {
                result.Add(cls);
            }
        }

        return result;
    }

    private static Dictionary<string, ClassDefinition> BuildClassMap(ModelPackage package)
    {
        var map = new Dictionary<string, ClassDefinition>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            if (!string.IsNullOrEmpty(cls.Id))
            {
                map.TryAdd(cls.Id, cls);
            }
        }

        return map;
    }
}
