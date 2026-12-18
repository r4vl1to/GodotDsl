using System.Globalization;
using System.Text;
using Modeling.Core.Model;

namespace Modeling.Edit.Editing;

public static class ModelDefaults
{
    public static string BuildManualRenameWarning(string elementKindEs, string oldName, string newName) =>
        $"Aviso: renombrar {elementKindEs} '{oldName}' a '{newName}' puede dejar código desfasado en Manual/; los puntos afectados se verán al generar.";

    public static string BuildManualDeleteWarning(string elementKindEs, string elementName) =>
        $"Aviso: borrar {elementKindEs} '{elementName}' puede dejar código desfasado en Manual/; los puntos afectados se verán al generar.";

    public static string DetectKeyPrefix(ModelPackage package)
    {
        ArgumentNullException.ThrowIfNull(package);

        foreach (var cls in package.Classes)
        {
            if (TryExtractPrefix(cls.TagSerializationKey, out var prefix))
            {
                return prefix;
            }

            foreach (var group in cls.ComponentGroups)
            {
                if (TryExtractPrefix(group.SerializationKey, out prefix))
                {
                    return prefix;
                }
            }

            foreach (var reference in cls.References)
            {
                if (TryExtractPrefix(reference.SerializationKey, out prefix) ||
                    TryExtractPrefix(reference.ContainmentTagSerializationKey, out prefix))
                {
                    return prefix;
                }
            }
        }

        foreach (var en in package.Enums)
        {
            if (TryExtractPrefix(en.SerializationKey, out var prefix))
            {
                return prefix;
            }
        }

        string fallback = ToSnakeCase(package.Name);
        return string.IsNullOrEmpty(fallback) ? "model" : fallback;
    }

    public static string ToSnakeCase(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        string normalized = value.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(normalized.Length + 4);
        bool prevWasUnderscore = true;
        bool prevWasLowerOrDigit = false;

        foreach (char ch in normalized)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            if (char.IsLetterOrDigit(ch))
            {
                if (char.IsUpper(ch) && prevWasLowerOrDigit && !prevWasUnderscore)
                {
                    sb.Append('_');
                }

                sb.Append(char.ToLowerInvariant(ch));
                prevWasUnderscore = false;
                prevWasLowerOrDigit = char.IsLower(ch) || char.IsDigit(ch);
            }
            else if (!prevWasUnderscore)
            {
                sb.Append('_');
                prevWasUnderscore = true;
                prevWasLowerOrDigit = false;
            }
        }

        string result = sb.ToString().Trim('_');
        return result;
    }

    public static string GenerateUniqueClassName(ModelPackage package, string baseName = "NewClass")
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            existing.Add(cls.Name);
        }

        foreach (var dt in package.DataTypes)
        {
            existing.Add(dt.Name);
        }

        foreach (var en in package.Enums)
        {
            existing.Add(en.Name);
        }

        return MakeUniqueName(existing, baseName);
    }

    public static string GenerateUniqueMemberName(ClassDefinition cls, string baseName)
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attr in cls.Attributes)
        {
            existing.Add(attr.Name);
        }

        foreach (var reference in cls.References)
        {
            existing.Add(reference.Name);
        }

        foreach (var vrel in cls.ValueRelations)
        {
            existing.Add(vrel.Name);
        }

        return MakeUniqueName(existing, baseName);
    }

    public static string GenerateUniqueId(ModelPackage package, string prefix, string seedName)
    {
        var existing = CollectAllIds(package);
        string slug = ToSnakeCase(seedName);
        if (string.IsNullOrEmpty(slug))
        {
            slug = "item";
        }

        string candidate = $"{prefix}_{slug}";
        if (!existing.Contains(candidate))
        {
            return candidate;
        }

        int counter = 2;
        while (existing.Contains($"{candidate}_{counter}"))
        {
            counter++;
        }

        return $"{candidate}_{counter}";
    }

    public static string GenerateUniqueComponentGroupName(ModelPackage package, string className)
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            foreach (var group in cls.ComponentGroups)
            {
                existing.Add(group.Name);
            }
        }

        return MakeUniqueName(existing, $"{className}Data");
    }

    public static string GenerateUniqueComponentKey(ModelPackage package, string slugSeed)
    {
        var existing = CollectAllComponentKeys(package);
        string prefix = DetectKeyPrefix(package);
        string slug = ToSnakeCase(slugSeed);
        if (string.IsNullOrEmpty(slug))
        {
            slug = "component";
        }

        return MakeUniqueKey(existing, $"{prefix}.{slug}");
    }

    public static string GenerateUniqueTagKey(ModelPackage package, string slugSeed)
    {
        var existing = CollectAllTagKeys(package);
        string prefix = DetectKeyPrefix(package);
        string slug = ToSnakeCase(slugSeed);
        if (string.IsNullOrEmpty(slug))
        {
            slug = "tag";
        }

        return MakeUniqueKey(existing, $"{prefix}.tag.{slug}");
    }

    public static string GenerateUniqueContainmentTagName(ModelPackage package, string ownerName, string refName)
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            existing.Add(cls.Name);
            foreach (var r in cls.References)
            {
                if (!string.IsNullOrWhiteSpace(r.ContainmentTagName))
                {
                    existing.Add(r.ContainmentTagName);
                }
            }
        }

        string baseName = refName.EndsWith("Tag", StringComparison.Ordinal) ? refName : $"{refName}Tag";
        if (!existing.Contains(baseName))
        {
            return baseName;
        }

        return MakeUniqueName(existing, $"{ownerName}{baseName}");
    }

    public static string GenerateUniqueAttributeSerializationKey(ClassDefinition cls, string attrName)
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        foreach (var attr in cls.Attributes)
        {
            if (!string.IsNullOrWhiteSpace(attr.SerializationKey))
            {
                existing.Add(attr.SerializationKey);
            }
        }

        string slug = ToSnakeCase(attrName);
        if (string.IsNullOrEmpty(slug))
        {
            slug = "field";
        }

        return MakeUniqueKey(existing, slug);
    }

    public static string EnsureDefaultComponentGroup(ModelPackage package, ClassDefinition cls)
    {
        if (cls.ComponentGroups.Count > 0 && !string.IsNullOrWhiteSpace(cls.ComponentGroups[0].Id))
        {
            return cls.ComponentGroups[0].Id;
        }

        string groupName = GenerateUniqueComponentGroupName(package, cls.Name);
        string groupId = GenerateUniqueId(package, "grp", groupName);
        string groupKey = GenerateUniqueComponentKey(package, $"{cls.Name}_data");

        cls.ComponentGroups.Add(new ComponentGroupDefinition
        {
            Id = groupId,
            Name = groupName,
            SerializationKey = groupKey
        });

        return groupId;
    }

    public static string EnsureDefaultTypeId(ModelPackage package)
    {
        var stringType = package.DataTypes.FirstOrDefault(dt => dt.PrimitiveKind == PrimitiveKind.String);
        if (stringType is not null)
        {
            return stringType.Id;
        }

        if (package.DataTypes.Count > 0)
        {
            return package.DataTypes[0].Id;
        }

        if (package.Enums.Count > 0)
        {
            return package.Enums[0].Id;
        }

        var created = new DataTypeDefinition
        {
            Id = GenerateUniqueId(package, "dt", "string"),
            Name = "String",
            PrimitiveKind = PrimitiveKind.String
        };
        package.DataTypes.Add(created);
        return created.Id;
    }

    public static ModelValue? GetDefaultValueForType(ModelPackage package, string typeId, bool isNullable)
    {
        if (isNullable)
        {
            return null;
        }

        var dt = package.DataTypes.FirstOrDefault(d => string.Equals(d.Id, typeId, StringComparison.Ordinal));
        if (dt is not null)
        {
            return dt.PrimitiveKind switch
            {
                PrimitiveKind.String => ModelValue.FromString(string.Empty),
                PrimitiveKind.Int32 or PrimitiveKind.Int64 or PrimitiveKind.Byte or PrimitiveKind.Decimal => ModelValue.FromInteger(0),
                PrimitiveKind.Single or PrimitiveKind.Double => ModelValue.FromFloat(0.0),
                PrimitiveKind.Boolean => ModelValue.FromBoolean(false),
                PrimitiveKind.Guid => null,
                _ => null
            };
        }

        var en = package.Enums.FirstOrDefault(e => string.Equals(e.Id, typeId, StringComparison.Ordinal));
        if (en is not null && en.Members.Count > 0)
        {
            return ModelValue.FromString(en.Members[0].Id);
        }

        return null;
    }

    public static bool TryParseDefaultValue(
        ModelPackage package,
        string typeId,
        bool isNullable,
        string? rawText,
        out ModelValue? parsed,
        out string? errorMessage)
    {
        parsed = null;
        errorMessage = null;

        var dt = package.DataTypes.FirstOrDefault(d => string.Equals(d.Id, typeId, StringComparison.Ordinal));
        if (dt is not null)
        {
            if (string.IsNullOrEmpty(rawText))
            {
                if (isNullable)
                {
                    parsed = null;
                    return true;
                }

                if (dt.PrimitiveKind == PrimitiveKind.String)
                {
                    parsed = ModelValue.FromString(string.Empty);
                    return true;
                }

                parsed = null;
                return true;
            }

            switch (dt.PrimitiveKind)
            {
                case PrimitiveKind.String:
                    parsed = ModelValue.FromString(rawText);
                    return true;

                case PrimitiveKind.Int32:
                    if (int.TryParse(rawText, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i32))
                    {
                        parsed = ModelValue.FromInteger(i32);
                        return true;
                    }

                    errorMessage = $"Valor por defecto inválido para Int32: '{rawText}'.";
                    return false;

                case PrimitiveKind.Int64:
                    if (long.TryParse(rawText, NumberStyles.Integer, CultureInfo.InvariantCulture, out long i64))
                    {
                        parsed = ModelValue.FromInteger(i64);
                        return true;
                    }

                    errorMessage = $"Valor por defecto inválido para Int64: '{rawText}'.";
                    return false;

                case PrimitiveKind.Byte:
                    if (byte.TryParse(rawText, NumberStyles.Integer, CultureInfo.InvariantCulture, out byte b))
                    {
                        parsed = ModelValue.FromInteger(b);
                        return true;
                    }

                    errorMessage = $"Valor por defecto inválido para Byte (0..255): '{rawText}'.";
                    return false;

                case PrimitiveKind.Single:
                case PrimitiveKind.Double:
                    if (double.TryParse(rawText, NumberStyles.Float, CultureInfo.InvariantCulture, out double dbl) &&
                        !double.IsNaN(dbl) && !double.IsInfinity(dbl))
                    {
                        parsed = ModelValue.FromFloat(dbl);
                        return true;
                    }

                    errorMessage = $"Valor por defecto numérico inválido: '{rawText}'.";
                    return false;

                case PrimitiveKind.Decimal:
                    if (long.TryParse(rawText, NumberStyles.Integer, CultureInfo.InvariantCulture, out long decInt))
                    {
                        parsed = ModelValue.FromInteger(decInt);
                        return true;
                    }

                    if (double.TryParse(rawText, NumberStyles.Float, CultureInfo.InvariantCulture, out double decFlt) &&
                        !double.IsNaN(decFlt) && !double.IsInfinity(decFlt))
                    {
                        parsed = ModelValue.FromFloat(decFlt);
                        return true;
                    }

                    errorMessage = $"Valor por defecto decimal inválido: '{rawText}'.";
                    return false;

                case PrimitiveKind.Boolean:
                    if (bool.TryParse(rawText, out bool boolVal))
                    {
                        parsed = ModelValue.FromBoolean(boolVal);
                        return true;
                    }

                    errorMessage = $"Valor por defecto inválido para Boolean (usa true o false): '{rawText}'.";
                    return false;

                case PrimitiveKind.Guid:
                    if (Guid.TryParse(rawText, out _))
                    {
                        parsed = ModelValue.FromString(rawText);
                        return true;
                    }

                    errorMessage = $"Valor por defecto inválido para Guid: '{rawText}'.";
                    return false;
            }
        }

        var en = package.Enums.FirstOrDefault(e => string.Equals(e.Id, typeId, StringComparison.Ordinal));
        if (en is not null)
        {
            if (string.IsNullOrWhiteSpace(rawText))
            {
                parsed = isNullable ? null : GetDefaultValueForType(package, typeId, isNullable: false);
                return true;
            }

            var member = en.Members.FirstOrDefault(m =>
                string.Equals(m.Id, rawText, StringComparison.Ordinal) ||
                string.Equals(m.Name, rawText, StringComparison.Ordinal));

            if (member is not null)
            {
                parsed = ModelValue.FromString(member.Id);
                return true;
            }

            errorMessage = $"Valor '{rawText}' no corresponde a ningún miembro del enum '{en.Name}'.";
            return false;
        }

        errorMessage = $"Tipo desconocido '{typeId}'.";
        return false;
    }

    public static string FormatDefaultValueForEditor(ModelPackage package, AttributeDefinition attr)
    {
        if (attr.DefaultValue is null)
        {
            return string.Empty;
        }

        return attr.DefaultValue.Kind switch
        {
            ModelValueKind.String => attr.DefaultValue.StringValue ?? string.Empty,
            ModelValueKind.Integer => (attr.DefaultValue.IntegerValue ?? 0).ToString(CultureInfo.InvariantCulture),
            ModelValueKind.Float => (attr.DefaultValue.FloatValue ?? 0d).ToString("G", CultureInfo.InvariantCulture),
            ModelValueKind.Boolean => attr.DefaultValue.BooleanValue == true ? "true" : "false",
            _ => string.Empty
        };
    }

    public static void ApplyReferenceInvariants(
        ModelPackage package,
        ClassDefinition owner,
        ReferenceDefinition reference,
        bool wasContainment)
    {
        bool isSingleValued = reference.Cardinality is ReferenceCardinality.One or ReferenceCardinality.ZeroOrOne;

        // ReassignPolicy is only valid on non-derived single-valued references.
        if (reference.IsDerivedOpposite || !isSingleValued)
        {
            reference.ReassignPolicy = null;
        }
        else
        {
            reference.ReassignPolicy ??= ReassignPolicy.Replace;
        }

        // Link features are only valid on non-containment, non-derived multi-valued references.
        if (reference.IsContainment || reference.IsDerivedOpposite || isSingleValued)
        {
            reference.LinkAttributes = null;
            reference.UniqueBy = null;
            reference.DuplicateTargetPolicy = null;
        }

        if (reference.IsContainment)
        {
            reference.DeletePolicy = DeletePolicy.Cascade;
            reference.SerializationKey = null;
            reference.TargetFieldSerializationKey = null;

            if (string.IsNullOrWhiteSpace(reference.ContainmentTagName))
            {
                reference.ContainmentTagName = GenerateUniqueContainmentTagName(package, owner.Name, reference.Name);
            }

            if (string.IsNullOrWhiteSpace(reference.ContainmentTagSerializationKey))
            {
                reference.ContainmentTagSerializationKey = GenerateUniqueTagKey(package, $"{owner.Name}_{reference.Name}");
            }
        }
        else
        {
            if (wasContainment && reference.DeletePolicy == DeletePolicy.Cascade)
            {
                reference.DeletePolicy = DeletePolicy.Orphan;
            }

            reference.ContainmentTagName = null;
            reference.ContainmentTagSerializationKey = null;

            if (reference.IsDerivedOpposite)
            {
                reference.SerializationKey = null;
                reference.TargetFieldSerializationKey = null;
            }
            else
            {
                if (string.IsNullOrWhiteSpace(reference.SerializationKey))
                {
                    reference.SerializationKey = GenerateUniqueComponentKey(package, $"{owner.Name}_{reference.Name}_link");
                }

                if (string.IsNullOrWhiteSpace(reference.TargetFieldSerializationKey))
                {
                    string fieldSlug = ToSnakeCase(reference.Name);
                    reference.TargetFieldSerializationKey = string.IsNullOrEmpty(fieldSlug) ? "target" : fieldSlug;
                }
            }
        }
    }

    private static bool TryExtractPrefix(string? key, out string prefix)
    {
        if (!string.IsNullOrWhiteSpace(key))
        {
            int dotIndex = key.IndexOf('.');
            if (dotIndex > 0)
            {
                prefix = key[..dotIndex];
                return true;
            }
        }

        prefix = string.Empty;
        return false;
    }

    private static string MakeUniqueName(HashSet<string> existing, string baseName)
    {
        if (!existing.Contains(baseName))
        {
            return baseName;
        }

        int counter = 2;
        while (existing.Contains($"{baseName}{counter}"))
        {
            counter++;
        }

        return $"{baseName}{counter}";
    }

    private static string MakeUniqueKey(HashSet<string> existing, string baseKey)
    {
        if (!existing.Contains(baseKey))
        {
            return baseKey;
        }

        int counter = 2;
        while (existing.Contains($"{baseKey}_{counter}"))
        {
            counter++;
        }

        return $"{baseKey}_{counter}";
    }

    private static HashSet<string> CollectAllIds(ModelPackage package)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        AddIfNotEmpty(ids, package.Id);

        foreach (var dt in package.DataTypes)
        {
            AddIfNotEmpty(ids, dt.Id);
        }

        foreach (var en in package.Enums)
        {
            AddIfNotEmpty(ids, en.Id);
            foreach (var member in en.Members)
            {
                AddIfNotEmpty(ids, member.Id);
            }
        }

        foreach (var cls in package.Classes)
        {
            AddIfNotEmpty(ids, cls.Id);

            foreach (var group in cls.ComponentGroups)
            {
                AddIfNotEmpty(ids, group.Id);
            }

            foreach (var attr in cls.Attributes)
            {
                AddIfNotEmpty(ids, attr.Id);
            }

            foreach (var reference in cls.References)
            {
                AddIfNotEmpty(ids, reference.Id);
                if (reference.LinkAttributes is not null)
                {
                    foreach (var lattr in reference.LinkAttributes)
                    {
                        AddIfNotEmpty(ids, lattr.Id);
                    }
                }
            }

            foreach (var vrel in cls.ValueRelations)
            {
                AddIfNotEmpty(ids, vrel.Id);
                foreach (var attr in vrel.Attributes)
                {
                    AddIfNotEmpty(ids, attr.Id);
                }
            }
        }

        return ids;
    }

    private static HashSet<string> CollectAllComponentKeys(ModelPackage package)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            foreach (var group in cls.ComponentGroups)
            {
                AddIfNotEmpty(keys, group.SerializationKey);
            }

            foreach (var reference in cls.References)
            {
                AddIfNotEmpty(keys, reference.SerializationKey);
            }

            foreach (var vrel in cls.ValueRelations)
            {
                AddIfNotEmpty(keys, vrel.SerializationKey);
            }
        }

        return keys;
    }

    private static HashSet<string> CollectAllTagKeys(ModelPackage package)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var cls in package.Classes)
        {
            AddIfNotEmpty(keys, cls.TagSerializationKey);
            foreach (var reference in cls.References)
            {
                AddIfNotEmpty(keys, reference.ContainmentTagSerializationKey);
            }
        }

        return keys;
    }

    private static void AddIfNotEmpty(HashSet<string> set, string? value)
    {
        if (!string.IsNullOrWhiteSpace(value))
        {
            set.Add(value);
        }
    }
}
