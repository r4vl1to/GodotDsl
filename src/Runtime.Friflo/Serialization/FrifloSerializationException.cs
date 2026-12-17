namespace Runtime.Friflo.Serialization;

public enum FrifloSerializationErrorKind
{
    NonEmptyStore,
    InvalidJson,
    InvalidEntityId,
    DuplicateEntityId,
    UnknownEntityProperty,
    UnknownTagKey,
    UnknownComponentKey,
    UnknownFieldKey,
    MissingRequiredField,
    InvalidFieldType,
    UnknownEnumValue,
    MissingTargetEntity,
    InvalidHierarchy,
    UnregisteredRuntimeType
}

public sealed class FrifloSerializationException : Exception
{
    public FrifloSerializationErrorKind Kind { get; }

    public FrifloSerializationException(FrifloSerializationErrorKind kind, string message)
        : base(message)
    {
        Kind = kind;
    }

    public FrifloSerializationException(FrifloSerializationErrorKind kind, string message, Exception innerException)
        : base(message, innerException)
    {
        Kind = kind;
    }
}
