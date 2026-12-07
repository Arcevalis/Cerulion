using System.Collections.Generic;

namespace Cerulion.ZSharp.Ast;

/// <summary>
/// A parsed expression. These nodes are the output of the parser only: they are
/// resolved into bound expressions by the semantic layer, which is what the
/// compiler backend consumes.
/// </summary>
public abstract class ZSharpExpression
{
    public readonly ZSharpSpan Span;

    protected ZSharpExpression(ZSharpSpan span)
    {
        Span = span;
    }
}

/// <summary>
/// A literal integer, float, string, boolean or <c>null</c>. <see cref="Text"/>
/// is the source spelling except for strings, where it is the decoded value.
/// </summary>
public sealed class ZSharpLiteralExpression : ZSharpExpression
{
    public enum LiteralKind
    {
        Integer,
        Float,
        String,
        Boolean,
        Null
    }

    public readonly LiteralKind Kind;
    public readonly string Text;
    public readonly long Integer;
    public readonly double Real;
    public readonly bool Boolean;

    public ZSharpLiteralExpression(LiteralKind kind, string text, long integer, double real, bool boolean, ZSharpSpan span)
        : base(span)
    {
        Kind = kind;
        Text = text;
        Integer = integer;
        Real = real;
        Boolean = boolean;
    }
}

/// <summary>
/// A simple name: a local, a field, a constant, an enum member or a type used in
/// a cast. Resolution happens in the semantic layer.
/// </summary>
public sealed class ZSharpNameExpression : ZSharpExpression
{
    public readonly string Name;

    public ZSharpNameExpression(string name, ZSharpSpan span) : base(span)
    {
        Name = name;
    }
}

/// <summary>The <c>self</c> keyword.</summary>
public sealed class ZSharpSelfExpression : ZSharpExpression
{
    public ZSharpSelfExpression(ZSharpSpan span) : base(span)
    {
    }
}

/// <summary>The <c>super</c> keyword, only valid as the target of a call.</summary>
public sealed class ZSharpSuperExpression : ZSharpExpression
{
    public ZSharpSuperExpression(ZSharpSpan span) : base(span)
    {
    }
}

/// <summary><c>Target.Member</c>, and the field access part of a method call.</summary>
public sealed class ZSharpMemberExpression : ZSharpExpression
{
    public readonly ZSharpExpression Target;
    public readonly string Member;

    public ZSharpMemberExpression(ZSharpExpression target, string member, ZSharpSpan span) : base(span)
    {
        Target = target;
        Member = member;
    }
}

/// <summary>
/// A call. <see cref="Target"/> is a <see cref="ZSharpMemberExpression"/> for
/// instance and super calls, or any other expression for a plain function call.
/// </summary>
public sealed class ZSharpCallExpression : ZSharpExpression
{
    public readonly ZSharpExpression Target;
    public readonly List<ZSharpExpression> Arguments;

    public ZSharpCallExpression(ZSharpExpression target, List<ZSharpExpression> arguments, ZSharpSpan span) : base(span)
    {
        Target = target;
        Arguments = arguments;
    }
}

/// <summary>An index expression. <c>names[i]</c> reads one array element.</summary>
public sealed class ZSharpIndexExpression : ZSharpExpression
{
    public readonly ZSharpExpression Target;
    public readonly ZSharpExpression Index;

    public ZSharpIndexExpression(ZSharpExpression target, ZSharpExpression index, ZSharpSpan span) : base(span)
    {
        Target = target;
        Index = index;
    }
}

/// <summary>
/// A vector literal: <c>(x, y)</c> or <c>(x, y, z)</c>. Two elements make a
/// <c>Vector2</c> and three a <c>Vector3</c>; the semantic layer decides which
/// type it is and rejects a pair where a <c>Vector3</c> is expected.
/// </summary>
public sealed class ZSharpVectorExpression : ZSharpExpression
{
    public readonly List<ZSharpExpression> Elements;

    public ZSharpVectorExpression(List<ZSharpExpression> elements, ZSharpSpan span) : base(span)
    {
        Elements = elements;
    }
}

/// <summary>
/// The <c>{ a, b, c }</c> initializer of an array local. Only valid as the
/// initializer of a declaration that also has the <c>[]</c> form.
/// </summary>
public sealed class ZSharpArrayInitializerExpression : ZSharpExpression
{
    public readonly List<ZSharpExpression> Elements;

    public ZSharpArrayInitializerExpression(List<ZSharpExpression> elements, ZSharpSpan span) : base(span)
    {
        Elements = elements;
    }
}

/// <summary>A prefix or postfix unary operator.</summary>
public sealed class ZSharpUnaryExpression : ZSharpExpression
{
    public readonly string Operator;
    public readonly ZSharpExpression Operand;
    public readonly bool Postfix;

    public ZSharpUnaryExpression(string @operator, ZSharpExpression operand, bool postfix, ZSharpSpan span) : base(span)
    {
        Operator = @operator;
        Operand = operand;
        Postfix = postfix;
    }
}

/// <summary>A binary operator, including the <c>..</c> string concatenation operator.</summary>
public sealed class ZSharpBinaryExpression : ZSharpExpression
{
    public readonly string Operator;
    public readonly ZSharpExpression Left;
    public readonly ZSharpExpression Right;

    public ZSharpBinaryExpression(string @operator, ZSharpExpression left, ZSharpExpression right, ZSharpSpan span) : base(span)
    {
        Operator = @operator;
        Left = left;
        Right = right;
    }
}

/// <summary><c>Condition ? WhenTrue : WhenFalse</c>.</summary>
public sealed class ZSharpConditionalExpression : ZSharpExpression
{
    public readonly ZSharpExpression Condition;
    public readonly ZSharpExpression WhenTrue;
    public readonly ZSharpExpression WhenFalse;

    public ZSharpConditionalExpression(ZSharpExpression condition, ZSharpExpression whenTrue, ZSharpExpression whenFalse,
        ZSharpSpan span) : base(span)
    {
        Condition = condition;
        WhenTrue = whenTrue;
        WhenFalse = whenFalse;
    }
}

/// <summary>An assignment, including the compound forms such as <c>+=</c>.</summary>
public sealed class ZSharpAssignmentExpression : ZSharpExpression
{
    public readonly string Operator;
    public readonly ZSharpExpression Target;
    public readonly ZSharpExpression Value;

    public ZSharpAssignmentExpression(string @operator, ZSharpExpression target, ZSharpExpression value, ZSharpSpan span)
        : base(span)
    {
        Operator = @operator;
        Target = target;
        Value = value;
    }
}

/// <summary><c>Expression as Type</c>.</summary>
public sealed class ZSharpCastExpression : ZSharpExpression
{
    public readonly ZSharpTypeName Type;
    public readonly ZSharpExpression Operand;

    public ZSharpCastExpression(ZSharpTypeName type, ZSharpExpression operand, ZSharpSpan span) : base(span)
    {
        Type = type;
        Operand = operand;
    }
}

/// <summary>
/// <c>actor is "Class"</c>. ZScript resolves the class at compile time, so the
/// check becomes a definition hierarchy test at run time.
/// </summary>
public sealed class ZSharpIsExpression : ZSharpExpression
{
    public readonly ZSharpExpression Operand;
    public readonly string ClassName;

    public ZSharpIsExpression(ZSharpExpression operand, string className, ZSharpSpan span) : base(span)
    {
        Operand = operand;
        ClassName = className;
    }
}
