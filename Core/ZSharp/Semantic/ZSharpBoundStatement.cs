using System.Collections.Generic;

namespace Cerulion.ZSharp.Semantic;

/// <summary>A resolved statement.</summary>
public abstract class ZSharpBoundStatement
{
    public readonly ZSharpSpan Span;

    protected ZSharpBoundStatement(ZSharpSpan span)
    {
        Span = span;
    }
}

public sealed class ZSharpBoundBlock : ZSharpBoundStatement
{
    public readonly IReadOnlyList<ZSharpBoundStatement> Statements;

    public ZSharpBoundBlock(IReadOnlyList<ZSharpBoundStatement> statements, ZSharpSpan span) : base(span)
    {
        Statements = statements;
    }
}

public sealed class ZSharpBoundLocalDeclaration : ZSharpBoundStatement
{
    public readonly ZSharpLocalInfo Local;
    public readonly ZSharpBoundExpression? Initializer;

    public ZSharpBoundLocalDeclaration(ZSharpLocalInfo local, ZSharpBoundExpression? initializer, ZSharpSpan span)
        : base(span)
    {
        Local = local;
        Initializer = initializer;
    }
}

public sealed class ZSharpBoundExpressionStatement : ZSharpBoundStatement
{
    public readonly ZSharpBoundExpression Expression;

    public ZSharpBoundExpressionStatement(ZSharpBoundExpression expression, ZSharpSpan span) : base(span)
    {
        Expression = expression;
    }
}

public sealed class ZSharpBoundIf : ZSharpBoundStatement
{
    public readonly ZSharpBoundExpression Condition;
    public readonly ZSharpBoundStatement Then;
    public readonly ZSharpBoundStatement? Else;

    public ZSharpBoundIf(ZSharpBoundExpression condition, ZSharpBoundStatement then, ZSharpBoundStatement? @else,
        ZSharpSpan span) : base(span)
    {
        Condition = condition;
        Then = then;
        Else = @else;
    }
}

public sealed class ZSharpBoundWhile : ZSharpBoundStatement
{
    public readonly ZSharpBoundExpression Condition;
    public readonly ZSharpBoundStatement Body;

    public ZSharpBoundWhile(ZSharpBoundExpression condition, ZSharpBoundStatement body, ZSharpSpan span) : base(span)
    {
        Condition = condition;
        Body = body;
    }
}

public sealed class ZSharpBoundDoWhile : ZSharpBoundStatement
{
    public readonly ZSharpBoundStatement Body;
    public readonly ZSharpBoundExpression Condition;

    public ZSharpBoundDoWhile(ZSharpBoundStatement body, ZSharpBoundExpression condition, ZSharpSpan span)
        : base(span)
    {
        Body = body;
        Condition = condition;
    }
}

public sealed class ZSharpBoundFor : ZSharpBoundStatement
{
    /// <summary>
    /// The initializer statements. One C# <c>for</c> can only declare variables
    /// of a single type, which the binder enforces, so the list is emitted comma
    /// separated.
    /// </summary>
    public readonly IReadOnlyList<ZSharpBoundStatement> Initializer;

    public readonly ZSharpBoundExpression? Condition;
    public readonly ZSharpBoundExpression? Iterator;
    public readonly ZSharpBoundStatement Body;

    public ZSharpBoundFor(IReadOnlyList<ZSharpBoundStatement> initializer, ZSharpBoundExpression? condition,
        ZSharpBoundExpression? iterator, ZSharpBoundStatement body, ZSharpSpan span) : base(span)
    {
        Initializer = initializer;
        Condition = condition;
        Iterator = iterator;
        Body = body;
    }
}

public sealed class ZSharpBoundSwitchCase
{
    /// <summary>The folded case value, or null for <c>default</c>.</summary>
    public readonly ZSharpBoundLiteral? Value;
    public readonly IReadOnlyList<ZSharpBoundStatement> Statements;
    public readonly ZSharpSpan Span;

    public ZSharpBoundSwitchCase(ZSharpBoundLiteral? value, IReadOnlyList<ZSharpBoundStatement> statements,
        ZSharpSpan span)
    {
        Value = value;
        Statements = statements;
        Span = span;
    }
}

public sealed class ZSharpBoundSwitch : ZSharpBoundStatement
{
    public readonly ZSharpBoundExpression Expression;
    public readonly IReadOnlyList<ZSharpBoundSwitchCase> Cases;

    public ZSharpBoundSwitch(ZSharpBoundExpression expression, IReadOnlyList<ZSharpBoundSwitchCase> cases,
        ZSharpSpan span) : base(span)
    {
        Expression = expression;
        Cases = cases;
    }
}

public sealed class ZSharpBoundBreak : ZSharpBoundStatement
{
    public ZSharpBoundBreak(ZSharpSpan span) : base(span)
    {
    }
}

public sealed class ZSharpBoundContinue : ZSharpBoundStatement
{
    public ZSharpBoundContinue(ZSharpSpan span) : base(span)
    {
    }
}

public sealed class ZSharpBoundReturn : ZSharpBoundStatement
{
    public readonly ZSharpBoundExpression? Value;

    public ZSharpBoundReturn(ZSharpBoundExpression? value, ZSharpSpan span) : base(span)
    {
        Value = value;
    }
}

public sealed class ZSharpBoundEmpty : ZSharpBoundStatement
{
    public ZSharpBoundEmpty(ZSharpSpan span) : base(span)
    {
    }
}
