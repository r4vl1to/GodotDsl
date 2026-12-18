using Modeling.Core.Model;

namespace Modeling.Edit.Editing;

public sealed record EditResult(
    string? ElementId,
    string? ManualCodeWarning = null);

public sealed record DeleteImpact(
    string ElementName,
    string ElementKind,
    int AffectedSubclasses,
    int AffectedIncomingReferences,
    int AffectedOppositeReferences);

public sealed record SaveResult(
    string ModelPath,
    string LayoutPath,
    string? ModelBackupPath,
    string? LayoutBackupPath);

public sealed record EnumMemberOption(string Id, string Name);

public sealed record TypeOption(
    string Id,
    string Name,
    bool IsEnum,
    PrimitiveKind? PrimitiveKind,
    IReadOnlyList<EnumMemberOption> EnumMembers);

public sealed record ClassOption(string Id, string Name, bool IsAbstract, bool IsMarker);
