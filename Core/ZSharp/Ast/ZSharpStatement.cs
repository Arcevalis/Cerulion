using System.Collections.Generic;

namespace Cerulion.ZSharp.Ast;

/// <summary>
/// A parsed statement inside a function body. Resolution and type checking
/// happen in the semantic layer.
/// </summary>
public abstract class ZSharpStatement
{
    public readonly ZSharpSpan Span;

    protected ZSharpStatement(ZSharpSpan span)
    {
        Span = span;
    }
}

/// <summary>A <c>{ ... }</c> block, which also opens a new scope.</summary>
public sealed class ZSharpBlockStatement : ZSharpStatement
{
    public readonly List<ZSharpStatement> Statements;

    public ZSharpBlockStatement(List<ZSharpStatement> statements, ZSharpSpan span) : base(span)
    {
        Statements = statements;
    }
}

/// <summary>
/// A local declaration, either <c>int x = 1;</c> or the inferred
/// <c>let x = 1;</c> form. <see cref="IsArray"/> marks
/// <c>String names[] = { ... }</c>, which is a fixed size array local.
/// </summary>
public sealed class ZSharpLocalDeclarationStatement : ZSharpStatement
{
    public readonly ZSharpTypeName? DeclaredType;
    public readonly string Name;
    public readonly ZSharpExpression? Initializer;
    public readonly bool IsArray;

    public ZSharpLocalDeclarationStatement(ZSharpTypeName? declaredType, string name, ZSharpExpression? initializer,
        ZSharpSpan span, bool isArray = false) : base(span)
    {
        DeclaredType = declaredType;
        Name = name;
        Initializer = initializer;
        IsArray = isArray;
    }
}

public sealed class ZSharpIfStatement : ZSharpStatement
{
    public readonly ZSharpExpression Condition;
    public readonly ZSharpStatement Then;
    public readonly ZSharpStatement? Else;

    public ZSharpIfStatement(ZSharpExpression condition, ZSharpStatement then, ZSharpStatement? @else, ZSharpSpan span)
        : base(span)
    {
        Condition = condition;
        Then = then;
        Else = @else;
    }
}

public sealed class ZSharpWhileStatement : ZSharpStatement
{
    public readonly ZSharpExpression Condition;
    public readonly ZSharpStatement Body;

    public ZSharpWhileStatement(ZSharpExpression condition, ZSharpStatement body, ZSharpSpan span) : base(span)
    {
        Condition = condition;
        Body = body;
    }
}

public sealed class ZSharpDoWhileStatement : ZSharpStatement
{
    public readonly ZSharpStatement Body;
    public readonly ZSharpExpression Condition;

    public ZSharpDoWhileStatement(ZSharpStatement body, ZSharpExpression condition, ZSharpSpan span) : base(span)
    {
        Body = body;
        Condition = condition;
    }
}

public sealed class ZSharpForStatement : ZSharpStatement
{
    public readonly ZSharpStatement? Initializer;
    public readonly ZSharpExpression? Condition;
    public readonly ZSharpExpression? Iterator;
    public readonly ZSharpStatement Body;

    public ZSharpForStatement(ZSharpStatement? initializer, ZSharpExpression? condition, ZSharpExpression? iterator,
        ZSharpStatement body, ZSharpSpan span) : base(span)
    {
        Initializer = initializer;
        Condition = condition;
        Iterator = iterator;
        Body = body;
    }
}

public sealed class ZSharpSwitchCase
{
    /// <summary>Null for the <c>default</c> case.</summary>
    public readonly ZSharpExpression? Value;
    public readonly List<ZSharpStatement> Statements = [];
    public readonly ZSharpSpan Span;

    public ZSharpSwitchCase(ZSharpExpression? value, ZSharpSpan span)
    {
        Value = value;
        Span = span;
    }
}

public sealed class ZSharpSwitchStatement : ZSharpStatement
{
    public readonly ZSharpExpression Expression;
    public readonly List<ZSharpSwitchCase> Cases;

    public ZSharpSwitchStatement(ZSharpExpression expression, List<ZSharpSwitchCase> cases, ZSharpSpan span) : base(span)
    {
        Expression = expression;
        Cases = cases;
    }
}

public sealed class ZSharpBreakStatement : ZSharpStatement
{
    public ZSharpBreakStatement(ZSharpSpan span) : base(span)
    {
    }
}

public sealed class ZSharpContinueStatement : ZSharpStatement
{
    public ZSharpContinueStatement(ZSharpSpan span) : base(span)
    {
    }
}

public sealed class ZSharpReturnStatement : ZSharpStatement
{
    public readonly ZSharpExpression? Value;

    public ZSharpReturnStatement(ZSharpExpression? value, ZSharpSpan span) : base(span)
    {
        Value = value;
    }
}

public sealed class ZSharpExpressionStatement : ZSharpStatement
{
    public readonly ZSharpExpression Expression;

    public ZSharpExpressionStatement(ZSharpExpression expression, ZSharpSpan span) : base(span)
    {
        Expression = expression;
    }
}

public sealed class ZSharpEmptyStatement : ZSharpStatement
{
    public ZSharpEmptyStatement(ZSharpSpan span) : base(span)
    {
    }
}
