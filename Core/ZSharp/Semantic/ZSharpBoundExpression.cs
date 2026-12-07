using System.Collections.Generic;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// A resolved expression. Every node carries its type and the symbol it
/// resolved to, so a backend can generate code without looking anything up
/// again.
/// </summary>
public abstract class ZSharpBoundExpression
{
    public readonly ZSharpTypeInfo Type;
    public readonly ZSharpSpan Span;

    protected ZSharpBoundExpression(ZSharpTypeInfo type, ZSharpSpan span)
    {
        Type = type;
        Span = span;
    }
}

/// <summary>A literal, including folded constants and enum members.</summary>
public sealed class ZSharpBoundLiteral : ZSharpBoundExpression
{
    public readonly long Integer;
    public readonly double Real;
    public readonly string Text;
    public readonly bool Boolean;
    public readonly bool IsFloatingPoint;
    public readonly bool IsString;
    public readonly bool IsBoolean;
    public readonly bool IsNull;

    private ZSharpBoundLiteral(ZSharpTypeInfo type, long integer, double real, string text, bool boolean,
        bool isFloatingPoint, bool isString, bool isBoolean, bool isNull, ZSharpSpan span) : base(type, span)
    {
        Integer = integer;
        Real = real;
        Text = text;
        Boolean = boolean;
        IsFloatingPoint = isFloatingPoint;
        IsString = isString;
        IsBoolean = isBoolean;
        IsNull = isNull;
    }

    public static ZSharpBoundLiteral FromInteger(long value, ZSharpSpan span) =>
        new(ZSharpTypeInfo.Int, value, value, string.Empty, value != 0, false, false, false, false, span);

    public static ZSharpBoundLiteral FromDouble(double value, ZSharpSpan span) =>
        new(ZSharpTypeInfo.Double, (long)value, value, string.Empty, value != 0, true, false, false, false, span);

    public static ZSharpBoundLiteral FromString(string value, ZSharpSpan span) =>
        new(ZSharpTypeInfo.String, 0, 0, value, false, false, true, false, false, span);

    public static ZSharpBoundLiteral FromBoolean(bool value, ZSharpSpan span) =>
        new(ZSharpTypeInfo.Bool, value ? 1 : 0, value ? 1 : 0, string.Empty, value, false, false, true, false, span);

    public static ZSharpBoundLiteral FromNull(ZSharpSpan span) =>
        new(ZSharpTypeInfo.Null, 0, 0, string.Empty, false, false, false, false, true, span);
}

public sealed class ZSharpBoundError : ZSharpBoundExpression
{
    public ZSharpBoundError(ZSharpSpan span) : base(ZSharpTypeInfo.Error, span)
    {
    }
}

public sealed class ZSharpBoundSelf : ZSharpBoundExpression
{
    public ZSharpBoundSelf(ZSharpTypeInfo type, ZSharpSpan span) : base(type, span)
    {
    }
}

/// <summary>A fixed size array built from an initializer list.</summary>
public sealed class ZSharpBoundArrayCreation : ZSharpBoundExpression
{
    public readonly IReadOnlyList<ZSharpBoundExpression> Elements;

    public ZSharpBoundArrayCreation(ZSharpTypeInfo elementType, IReadOnlyList<ZSharpBoundExpression> elements,
        ZSharpSpan span) : base(ZSharpTypeInfo.ForArray(elementType), span)
    {
        Elements = elements;
    }
}

/// <summary><c>names[i]</c>. The index is always an integer.</summary>
public sealed class ZSharpBoundIndex : ZSharpBoundExpression
{
    public readonly ZSharpBoundExpression Target;
    public readonly ZSharpBoundExpression Index;

    public ZSharpBoundIndex(ZSharpBoundExpression target, ZSharpBoundExpression index, ZSharpSpan span)
        : base(target.Type.Element!, span)
    {
        Target = target;
        Index = index;
    }
}

public sealed class ZSharpBoundLocal : ZSharpBoundExpression
{
    public readonly ZSharpLocalInfo Local;

    public ZSharpBoundLocal(ZSharpLocalInfo local, ZSharpSpan span) : base(local.Type, span)
    {
        Local = local;
    }
}

/// <summary>
/// A field read. <see cref="Target"/> is null for static fields; instance fields
/// always have a target, which is <see cref="ZSharpBoundSelf"/> for an implicit
/// <c>self</c>.
/// </summary>
public sealed class ZSharpBoundFieldAccess : ZSharpBoundExpression
{
    public readonly ZSharpFieldInfo Field;
    public readonly ZSharpBoundExpression? Target;

    public ZSharpBoundFieldAccess(ZSharpFieldInfo field, ZSharpBoundExpression? target, ZSharpSpan span)
        : base(field.Type, span)
    {
        Field = field;
        Target = target;
    }
}

/// <summary>
/// A method call. <see cref="IsSuperCall"/> selects the base implementation;
/// <see cref="Target"/> is null for static methods.
/// </summary>
public sealed class ZSharpBoundMethodCall : ZSharpBoundExpression
{
    public readonly ZSharpMethodInfo Method;
    public readonly ZSharpBoundExpression? Target;
    public readonly IReadOnlyList<ZSharpBoundExpression> Arguments;
    public readonly bool IsSuperCall;

    public ZSharpBoundMethodCall(ZSharpMethodInfo method, ZSharpBoundExpression? target,
        IReadOnlyList<ZSharpBoundExpression> arguments, bool isSuperCall, ZSharpSpan span)
        : base(method.ReturnType, span)
    {
        Method = method;
        Target = target;
        Arguments = arguments;
        IsSuperCall = isSuperCall;
    }
}

/// <summary>
/// A vector literal. Every element has already been converted to a number, so the
/// backend only has to pick the right value type.
/// </summary>
public sealed class ZSharpBoundVectorLiteral : ZSharpBoundExpression
{
    public readonly IReadOnlyList<ZSharpBoundExpression> Elements;

    public ZSharpBoundVectorLiteral(ZSharpTypeInfo type, IReadOnlyList<ZSharpBoundExpression> elements,
        ZSharpSpan span) : base(type, span)
    {
        Elements = elements;
    }
}

/// <summary>
/// A read only component or measurement of a vector, such as <c>vel.X</c>. M1
/// exposes these as values; writing one component is not possible because the
/// vector is a value type, so a write would be silently lost.
/// </summary>
public sealed class ZSharpBoundVectorMember : ZSharpBoundExpression
{
    public readonly ZSharpBoundExpression Target;
    public readonly string Member;

    /// <summary>
    /// True when the component can be written. Only a component of the actor's
    /// native Scale can, because it is written back through the entity; a local
    /// vector is a value and a component write would be lost.
    /// </summary>
    public readonly bool IsAssignable;

    public ZSharpBoundVectorMember(ZSharpBoundExpression target, string member, ZSharpTypeInfo type,
        ZSharpSpan span, bool isAssignable = false) : base(type, span)
    {
        Target = target;
        Member = member;
        IsAssignable = isAssignable;
    }
}

public sealed class ZSharpBoundUnary : ZSharpBoundExpression
{
    public readonly string Operator;
    public readonly ZSharpBoundExpression Operand;
    public readonly bool Postfix;

    public ZSharpBoundUnary(string @operator, ZSharpBoundExpression operand, bool postfix, ZSharpTypeInfo type,
        ZSharpSpan span) : base(type, span)
    {
        Operator = @operator;
        Operand = operand;
        Postfix = postfix;
    }
}

/// <summary>
/// A binary operator. <see cref="OperandType"/> is the type the operator works
/// on, which tells a backend whether a comparison is numeric, textual or an
/// entity identity check.
/// </summary>
public sealed class ZSharpBoundBinary : ZSharpBoundExpression
{
    public readonly string Operator;
    public readonly ZSharpBoundExpression Left;
    public readonly ZSharpBoundExpression Right;
    public readonly ZSharpTypeInfo OperandType;

    public ZSharpBoundBinary(string @operator, ZSharpBoundExpression left, ZSharpBoundExpression right,
        ZSharpTypeInfo operandType, ZSharpTypeInfo resultType, ZSharpSpan span) : base(resultType, span)
    {
        Operator = @operator;
        Left = left;
        Right = right;
        OperandType = operandType;
    }
}

/// <summary>
/// Converts a value to a condition. Objects test for a valid entity reference
/// and numbers test for non zero, which is how ZScript treats <c>if (target)</c>.
/// </summary>
public sealed class ZSharpBoundTruthTest : ZSharpBoundExpression
{
    public readonly ZSharpBoundExpression Operand;

    public ZSharpBoundTruthTest(ZSharpBoundExpression operand, ZSharpSpan span) : base(ZSharpTypeInfo.Bool, span)
    {
        Operand = operand;
    }
}

public sealed class ZSharpBoundConditional : ZSharpBoundExpression
{
    public readonly ZSharpBoundExpression Condition;
    public readonly ZSharpBoundExpression WhenTrue;
    public readonly ZSharpBoundExpression WhenFalse;

    public ZSharpBoundConditional(ZSharpBoundExpression condition, ZSharpBoundExpression whenTrue,
        ZSharpBoundExpression whenFalse, ZSharpTypeInfo type, ZSharpSpan span) : base(type, span)
    {
        Condition = condition;
        WhenTrue = whenTrue;
        WhenFalse = whenFalse;
    }
}

/// <summary>An assignment. <see cref="Target"/> is a local or a field access.</summary>
public sealed class ZSharpBoundAssignment : ZSharpBoundExpression
{
    public readonly string Operator;
    public readonly ZSharpBoundExpression Target;
    public readonly ZSharpBoundExpression Value;

    public ZSharpBoundAssignment(string @operator, ZSharpBoundExpression target, ZSharpBoundExpression value,
        ZSharpSpan span) : base(target.Type, span)
    {
        Operator = @operator;
        Target = target;
        Value = value;
    }
}

public sealed class ZSharpBoundCast : ZSharpBoundExpression
{
    public readonly ZSharpBoundExpression Operand;
    public readonly ZSharpTypeInfo TargetType;

    public ZSharpBoundCast(ZSharpBoundExpression operand, ZSharpTypeInfo targetType, ZSharpSpan span)
        : base(targetType, span)
    {
        Operand = operand;
        TargetType = targetType;
    }
}

/// <summary>An <c>is</c> class check.</summary>
public sealed class ZSharpBoundIs : ZSharpBoundExpression
{
    public readonly ZSharpBoundExpression Operand;
    public readonly string ClassName;

    public ZSharpBoundIs(ZSharpBoundExpression operand, string className, ZSharpSpan span)
        : base(ZSharpTypeInfo.Bool, span)
    {
        Operand = operand;
        ClassName = className;
    }
}

/// <summary>A read only value of the global <c>Level</c> object.</summary>
public sealed class ZSharpBoundLevelValue : ZSharpBoundExpression
{
    /// <summary>The property name on <see cref="Runtime.ZLevel"/>.</summary>
    public readonly string Property;

    public ZSharpBoundLevelValue(string property, ZSharpTypeInfo type, ZSharpSpan span) : base(type, span)
    {
        Property = property;
    }
}

/// <summary>
/// A <c>Color(...)</c> construction. The components are integers in the order the
/// reference declares: alpha first when there are four, red first when there are
/// three (and the alpha of that form is 0).
/// </summary>
public sealed class ZSharpBoundColorLiteral : ZSharpBoundExpression
{
    public readonly bool HasAlpha;
    public readonly IReadOnlyList<ZSharpBoundExpression> Components;

    public ZSharpBoundColorLiteral(bool hasAlpha, IReadOnlyList<ZSharpBoundExpression> components, ZSharpSpan span)
        : base(ZSharpTypeInfo.Color, span)
    {
        HasAlpha = hasAlpha;
        Components = components;
    }
}

/// <summary>
/// A read only engine global such as <c>gametic</c> or <c>smallfont</c>.
/// </summary>
public sealed class ZSharpBoundGlobal : ZSharpBoundExpression
{
    /// <summary>The property name on <see cref="Runtime.ZGlobals"/>.</summary>
    public readonly string Property;

    public ZSharpBoundGlobal(string property, ZSharpTypeInfo type, ZSharpSpan span) : base(type, span)
    {
        Property = property;
    }
}

/// <summary>
/// A call into a native function from <see cref="ZSharpNativeStatics"/>.
/// </summary>
/// <remarks>
/// <see cref="Arguments"/> holds the fixed arguments followed by the vararg tail,
/// and <see cref="VarArgStart"/> is the index the tail begins at. The generator
/// needs that split because the tail is passed as one boxed array.
/// </remarks>
public sealed class ZSharpBoundNativeCall : ZSharpBoundExpression
{
    public readonly ZSharpNativeFunctionInfo Function;

    /// <summary>The receiver for an instance call, or null for a static one.</summary>
    public readonly ZSharpBoundExpression? Receiver;

    public readonly IReadOnlyList<ZSharpBoundExpression> Arguments;

    /// <summary>The index of the first vararg argument, or -1 when there is none.</summary>
    public readonly int VarArgStart;

    /// <summary>
    /// The RNG stream the call names, for a function that takes one. Empty is the
    /// default stream; null means the function takes no stream at all.
    /// </summary>
    public readonly string? RngName;

    public ZSharpBoundNativeCall(ZSharpNativeFunctionInfo function, ZSharpBoundExpression? receiver,
        IReadOnlyList<ZSharpBoundExpression> arguments, int varArgStart, ZSharpSpan span, string? rngName = null)
        : base(function.ReturnType, span)
    {
        Function = function;
        Receiver = receiver;
        Arguments = arguments;
        VarArgStart = varArgStart;
        RngName = rngName;
    }
}

/// <summary>A global declared by <c>CVARINFO</c>.</summary>
public sealed class ZSharpBoundCVar : ZSharpBoundExpression
{
    public readonly string Name;

    public ZSharpBoundCVar(string name, ZSharpTypeInfo type, ZSharpSpan span) : base(type, span)
    {
        Name = name;
    }
}
