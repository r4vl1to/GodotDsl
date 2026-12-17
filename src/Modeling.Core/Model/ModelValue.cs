using System.Globalization;

namespace Modeling.Core.Model;

public enum ModelValueKind
{
    String,
    Integer,
    Float,
    Boolean
}

public sealed class ModelValue : IEquatable<ModelValue>
{
    public ModelValueKind Kind { get; }
    public string? StringValue { get; }
    public long? IntegerValue { get; }
    public double? FloatValue { get; }
    public bool? BooleanValue { get; }

    private ModelValue(ModelValueKind kind, string? stringValue, long? integerValue, double? floatValue, bool? booleanValue)
    {
        Kind = kind;
        StringValue = stringValue;
        IntegerValue = integerValue;
        FloatValue = floatValue;
        BooleanValue = booleanValue;
    }

    public static ModelValue FromString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new ModelValue(ModelValueKind.String, value, null, null, null);
    }

    public static ModelValue FromInteger(long value) =>
        new(ModelValueKind.Integer, null, value, null, null);

    public static ModelValue FromFloat(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Float default values must be finite numbers.");
        }

        return new ModelValue(ModelValueKind.Float, null, null, value, null);
    }

    public static ModelValue FromBoolean(bool value) =>
        new(ModelValueKind.Boolean, null, null, null, value);

    public bool Equals(ModelValue? other)
    {
        if (other is null) return false;
        if (ReferenceEquals(this, other)) return true;
        if (Kind != other.Kind) return false;

        return Kind switch
        {
            ModelValueKind.String => string.Equals(StringValue, other.StringValue, StringComparison.Ordinal),
            ModelValueKind.Integer => IntegerValue == other.IntegerValue,
            ModelValueKind.Float => BitConverter.DoubleToInt64Bits(FloatValue!.Value) == BitConverter.DoubleToInt64Bits(other.FloatValue!.Value),
            ModelValueKind.Boolean => BooleanValue == other.BooleanValue,
            _ => false
        };
    }

    public override bool Equals(object? obj) => obj is ModelValue other && Equals(other);

    public override int GetHashCode() => Kind switch
    {
        ModelValueKind.String => HashCode.Combine(Kind, StringValue),
        ModelValueKind.Integer => HashCode.Combine(Kind, IntegerValue),
        ModelValueKind.Float => HashCode.Combine(Kind, FloatValue),
        ModelValueKind.Boolean => HashCode.Combine(Kind, BooleanValue),
        _ => (int)Kind
    };

    public override string ToString() => Kind switch
    {
        ModelValueKind.String => $"\"{StringValue}\"",
        ModelValueKind.Integer => IntegerValue!.Value.ToString(CultureInfo.InvariantCulture),
        ModelValueKind.Float => FloatValue!.Value.ToString("G17", CultureInfo.InvariantCulture),
        ModelValueKind.Boolean => BooleanValue!.Value ? "true" : "false",
        _ => string.Empty
    };
}
