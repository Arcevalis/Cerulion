namespace Cerulion.ZSharp.Ast;

/// <summary>
/// A single value written in a <c>default</c> block or as an action function
/// argument. <see cref="Text"/> is the source spelling, except for strings
/// where it is the decoded value.
/// </summary>
public sealed class ZSharpValue
{
    public enum ValueKind
    {
        Integer,
        Double,
        String,
        Identifier,
        Boolean
    }

    public readonly ValueKind Kind;
    public readonly string Text;
    public readonly long Integer;
    public readonly double Real;
    public readonly ZSharpSpan Span;

    public ZSharpValue(ValueKind kind, string text, long integer, double real, ZSharpSpan span)
    {
        Kind = kind;
        Text = text;
        Integer = integer;
        Real = real;
        Span = span;
    }
}
