namespace Modeling.Core.Model;

public enum ReferenceCardinality
{
    One,
    ZeroOrOne,
    ZeroOrMany,
    OneOrMany
}

public enum DeletePolicy
{
    Cascade,
    Orphan,
    Restrict
}

public enum ReassignPolicy
{
    Replace,
    Reject
}

public enum OppositeConflictPolicy
{
    NotApplicable,
    Reject,
    Replace
}

public enum DuplicateTargetPolicy
{
    RejectIfLinkAttributesDiffer,
    Ignore,
    Replace
}
