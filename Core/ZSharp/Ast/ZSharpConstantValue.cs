namespace Cerulion.ZSharp.Ast;

/// <summary>
/// A resolved compile time constant value.
/// </summary>
public sealed class ZSharpConstantValue
{
    public enum ValueKind
    {
        Integer,
        Double,
        Boolean,
        String,

        /// <summary>
        /// The <c>null</c> literal. It is a constant so a parameter default can be one, which
        /// is how the reference declares optional object and struct arguments.
        /// </summary>
        Null
    }

    public readonly ValueKind Kind;
    public readonly long Integer;
    public readonly double Real;
    public readonly string Text;

    private ZSharpConstantValue(ValueKind kind, long integer, double real, string text)
    {
        Kind = kind;
        Integer = integer;
        Real = real;
        Text = text;
    }

    public static ZSharpConstantValue FromInteger(long value) => new(ValueKind.Integer, value, value, string.Empty);
    public static ZSharpConstantValue FromDouble(double value) => new(ValueKind.Double, (long)value, value, string.Empty);
    public static ZSharpConstantValue FromBoolean(bool value) => new(ValueKind.Boolean, value ? 1 : 0, value ? 1 : 0, string.Empty);
    public static ZSharpConstantValue FromString(string value) => new(ValueKind.String, 0, 0, value);
    public static ZSharpConstantValue FromNull() => new(ValueKind.Null, 0, 0, string.Empty);

    public bool IsNumeric => Kind is ValueKind.Integer or ValueKind.Boolean or ValueKind.Double;

    public bool IsNull => Kind == ValueKind.Null;

    public double AsDouble() => Kind switch
    {
        ValueKind.Double => Real,
        ValueKind.Integer => Integer,
        ValueKind.Boolean => Integer,
        _ => 0
    };

    public override string ToString() => Kind switch
    {
        ValueKind.String => Text,
        ValueKind.Boolean => Integer != 0 ? "true" : "false",
        ValueKind.Double => Real.ToString("0.0###############", System.Globalization.CultureInfo.InvariantCulture),
        ValueKind.Null => "null",
        _ => Integer.ToString(System.Globalization.CultureInfo.InvariantCulture)
    };
}
