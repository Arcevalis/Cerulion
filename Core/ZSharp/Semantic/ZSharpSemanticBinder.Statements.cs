using System.Collections.Generic;
using Cerulion.ZSharp.Ast;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// Statement binding: scopes, control flow rules and return type checking.
/// </summary>
public sealed partial class ZSharpSemanticBinder
{
    private ZSharpBoundBlock BindBlock(ZSharpBlockStatement block, ZSharpScope scope, ZSharpClassInfo selfClass,
        bool inStatic)
    {
        scope.Enter();
        List<ZSharpBoundStatement> statements = [];

        foreach (var statement in block.Statements)
            statements.Add(BindStatement(statement, scope, selfClass, inStatic));

        scope.Exit();
        return new ZSharpBoundBlock(statements, block.Span);
    }

    private ZSharpBoundStatement BindStatement(ZSharpStatement statement, ZSharpScope scope, ZSharpClassInfo selfClass,
        bool inStatic)
    {
        if (m_statementDepth >= MaxStatementDepth)
        {
            SemanticError("Statements are nested too deeply", statement.Span);
            return new ZSharpBoundEmpty(statement.Span);
        }

        m_statementDepth++;
        try
        {
            return BindStatementCore(statement, scope, selfClass, inStatic);
        }
        finally
        {
            m_statementDepth--;
        }
    }

    private ZSharpBoundStatement BindStatementCore(ZSharpStatement statement, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        switch (statement)
        {
            case ZSharpBlockStatement block:
                return BindBlock(block, scope, selfClass, inStatic);
            case ZSharpLocalDeclarationStatement local:
                return BindLocalDeclaration(local, scope, selfClass, inStatic);
            case ZSharpExpressionStatement expression:
                {
                    ZSharpBoundExpression bound = BindExpression(expression.Expression, scope, selfClass, inStatic);
                    if (bound is ZSharpBoundError)
                        return new ZSharpBoundEmpty(expression.Span);

                    // C# only allows an assignment, a call or an increment where an
                    // expression statement is expected (CS0201), so anything else is
                    // reported here instead of failing the whole script.
                    if (!IsStatementExpression(bound))
                        SemanticError("Only an assignment or a function call can be used as a statement", expression.Span);

                    return new ZSharpBoundExpressionStatement(bound, expression.Span);
                }
            case ZSharpIfStatement @if:
                {
                    ZSharpBoundExpression condition = BindCondition(@if.Condition, scope, selfClass, inStatic);
                    ZSharpBoundStatement then = BindStatement(@if.Then, scope, selfClass, inStatic);
                    ZSharpBoundStatement? @else = @if.Else != null
                        ? BindStatement(@if.Else, scope, selfClass, inStatic)
                        : null;
                    return new ZSharpBoundIf(condition, then, @else, @if.Span);
                }
            case ZSharpWhileStatement @while:
                {
                    ZSharpBoundExpression condition = BindCondition(@while.Condition, scope, selfClass, inStatic);
                    m_loopDepth++;
                    ZSharpBoundStatement body = BindStatement(@while.Body, scope, selfClass, inStatic);
                    m_loopDepth--;
                    return new ZSharpBoundWhile(condition, body, @while.Span);
                }
            case ZSharpDoWhileStatement @do:
                {
                    m_loopDepth++;
                    ZSharpBoundStatement body = BindStatement(@do.Body, scope, selfClass, inStatic);
                    m_loopDepth--;
                    ZSharpBoundExpression condition = BindCondition(@do.Condition, scope, selfClass, inStatic);
                    return new ZSharpBoundDoWhile(body, condition, @do.Span);
                }
            case ZSharpForStatement @for:
                return BindFor(@for, scope, selfClass, inStatic);
            case ZSharpSwitchStatement @switch:
                return BindSwitch(@switch, scope, selfClass, inStatic);
            case ZSharpBreakStatement @break:
                if (m_loopDepth == 0 && m_switchDepth == 0)
                    SemanticError("'break' outside of a loop or switch", @break.Span);

                return new ZSharpBoundBreak(@break.Span);
            case ZSharpContinueStatement @continue:
                if (m_loopDepth == 0)
                    SemanticError("'continue' outside of a loop", @continue.Span);

                return new ZSharpBoundContinue(@continue.Span);
            case ZSharpReturnStatement @return:
                return BindReturn(@return, scope, selfClass, inStatic);
            case ZSharpEmptyStatement empty:
                return new ZSharpBoundEmpty(empty.Span);
        }

        SemanticError("Unsupported statement", statement.Span);
        return new ZSharpBoundEmpty(statement.Span);
    }

    private static bool IsStatementExpression(ZSharpBoundExpression expression) => expression switch
    {
        ZSharpBoundAssignment => true,
        ZSharpBoundMethodCall => true,
        ZSharpBoundNativeCall => true,
        ZSharpBoundUnary { Operator: "++" or "--" } => true,
        _ => false
    };

    private ZSharpBoundLocalDeclaration BindLocalDeclaration(ZSharpLocalDeclarationStatement declaration,
        ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        if (declaration.IsArray)
            return BindArrayLocal(declaration, scope, selfClass, inStatic);

        ZSharpBoundExpression? initializer = declaration.Initializer != null
            ? BindExpression(declaration.Initializer, scope, selfClass, inStatic)
            : null;

        ZSharpTypeInfo type;
        if (declaration.DeclaredType != null)
        {
            type = ResolveType(declaration.DeclaredType);
        }
        else if (initializer is { Type.IsNull: true })
        {
            // `let x = null` has no type to infer and would emit a default of the
            // wrong CLR type, which C# rejects (CS0029).
            SemanticError($"Local '{declaration.Name}' cannot be declared from null; give it a type", declaration.Span);
            type = ZSharpTypeInfo.Error;
        }
        else if (initializer != null && !initializer.Type.IsError)
        {
            type = initializer.Type;
        }
        else
        {
            type = ZSharpTypeInfo.Error;
        }

        if (type.IsVoid)
        {
            SemanticError($"Local '{declaration.Name}' cannot have type void", declaration.Span);
            type = ZSharpTypeInfo.Error;
        }

        // A struct value is constructed when it is declared and always exists, so it has no
        // null state. Allowing one would make the first field read fault the behavior.
        if (type.IsClass && type.Class is { IsValueStruct: true } valueStruct &&
            initializer is { Type.IsNull: true })
        {
            SemanticError($"Local '{declaration.Name}' is '{valueStruct.Name}', a value that cannot be null",
                declaration.Span);
            type = ZSharpTypeInfo.Error;
        }

        ZSharpLocalInfo? local = scope.Declare(declaration.Name, type, isParameter: false, declaration.Span);
        if (local == null)
        {
            SemanticError($"Local '{declaration.Name}' is declared more than once in this scope", declaration.Span);
            local = new ZSharpLocalInfo(declaration.Name, type, isParameter: false, slot: -1, declaration.Span);
        }

        if (initializer != null && !initializer.Type.IsError && !type.IsError &&
            !ZSharpConversions.CanImplicitlyConvert(initializer.Type, type))
        {
            SemanticError(
                $"Local '{declaration.Name}' is '{type.DisplayName}' but its initializer is '{initializer.Type.DisplayName}'",
                declaration.Span);
        }
        else if (initializer != null)
        {
            initializer = Coerce(initializer, type, declaration.Span);
        }

        return new ZSharpBoundLocalDeclaration(local, initializer, declaration.Span);
    }

    /// <summary>
    /// A fixed size array local: the declared type is the element type and the
    /// initializer list fixes the length. ZScript has no growable local array.
    /// </summary>
    private ZSharpBoundLocalDeclaration BindArrayLocal(ZSharpLocalDeclarationStatement declaration,
        ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpTypeInfo elementType = declaration.DeclaredType != null
            ? ResolveType(declaration.DeclaredType)
            : ZSharpTypeInfo.Error;

        if (elementType.IsVoid || elementType.IsError)
        {
            if (elementType.IsVoid)
                SemanticError($"Local '{declaration.Name}' cannot have type void", declaration.Span);

            elementType = ZSharpTypeInfo.Error;
        }

        if (declaration.Initializer is not ZSharpArrayInitializerExpression list)
        {
            if (declaration.Initializer != null)
            {
                SemanticError(
                    $"Array local '{declaration.Name}' has to be initialized with a '{{ ... }}' list", declaration.Span);
            }

            ZSharpTypeInfo arrayType = elementType.IsError ? ZSharpTypeInfo.Error : ZSharpTypeInfo.ForArray(elementType);
            ZSharpLocalInfo? missing = scope.Declare(declaration.Name, arrayType, isParameter: false, declaration.Span);
            if (missing == null)
            {
                SemanticError($"Local '{declaration.Name}' is declared more than once in this scope", declaration.Span);
                missing = new ZSharpLocalInfo(declaration.Name, arrayType, isParameter: false, slot: -1,
                    declaration.Span);
            }

            return new ZSharpBoundLocalDeclaration(missing, null, declaration.Span);
        }

        List<ZSharpBoundExpression> elements = [];
        foreach (ZSharpExpression element in list.Elements)
        {
            ZSharpBoundExpression bound = BindExpression(element, scope, selfClass, inStatic);
            if (bound.Type.IsError || elementType.IsError)
            {
                elements.Add(bound);
                continue;
            }

            if (!ZSharpConversions.CanImplicitlyConvert(bound.Type, elementType))
            {
                SemanticError(
                    $"Array local '{declaration.Name}' is '{elementType.DisplayName}' but an element is '{bound.Type.DisplayName}'",
                    element.Span);
                elements.Add(bound);
                continue;
            }

            elements.Add(Coerce(bound, elementType, element.Span));
        }

        ZSharpTypeInfo type = elementType.IsError ? ZSharpTypeInfo.Error : ZSharpTypeInfo.ForArray(elementType);
        ZSharpLocalInfo? local = scope.Declare(declaration.Name, type, isParameter: false, declaration.Span);
        if (local == null)
        {
            SemanticError($"Local '{declaration.Name}' is declared more than once in this scope", declaration.Span);
            local = new ZSharpLocalInfo(declaration.Name, type, isParameter: false, slot: -1, declaration.Span);
        }

        ZSharpBoundExpression initializer = elementType.IsError
            ? new ZSharpBoundError(list.Span)
            : new ZSharpBoundArrayCreation(elementType, elements, list.Span);

        return new ZSharpBoundLocalDeclaration(local, initializer, declaration.Span);
    }

    private ZSharpBoundFor BindFor(ZSharpForStatement @for, ZSharpScope scope, ZSharpClassInfo selfClass,
        bool inStatic)
    {
        // The loop variable lives in a scope that also covers the condition and
        // the iterator, like C# and ZScript.
        scope.Enter();

        List<ZSharpBoundStatement> initializers = [];
        ZSharpStatement? initializerStatement = @for.Initializer;

        if (initializerStatement is ZSharpBlockStatement block)
        {
            // `for (int i = 0, j = 0; ...)` parses as one block of declarations.
            // They belong to the for scope, not to a nested block, or the condition
            // would not see them.
            foreach (var statement in block.Statements)
                initializers.Add(BindStatement(statement, scope, selfClass, inStatic));
        }
        else if (initializerStatement != null)
        {
            initializers.Add(BindStatement(initializerStatement, scope, selfClass, inStatic));
        }

        // One C# for statement can only declare variables of a single type.
        ZSharpTypeInfo? declaredType = null;
        foreach (var initializer in initializers)
        {
            if (initializer is not ZSharpBoundLocalDeclaration local)
                continue;

            if (declaredType == null)
                declaredType = local.Local.Type;
            else if (!declaredType.Equals(local.Local.Type))
                SemanticError("All variables declared in a for initializer must have the same type", local.Span);
        }

        ZSharpBoundExpression? condition = @for.Condition != null
            ? BindCondition(@for.Condition, scope, selfClass, inStatic)
            : null;

        ZSharpBoundExpression? iterator = @for.Iterator != null
            ? BindExpression(@for.Iterator, scope, selfClass, inStatic)
            : null;

        m_loopDepth++;
        ZSharpBoundStatement body = BindStatement(@for.Body, scope, selfClass, inStatic);
        m_loopDepth--;

        scope.Exit();
        return new ZSharpBoundFor(initializers, condition, iterator, body, @for.Span);
    }

    private ZSharpBoundSwitch BindSwitch(ZSharpSwitchStatement @switch, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpBoundExpression expression = BindExpression(@switch.Expression, scope, selfClass, inStatic);

        // M1 switches on an integer. A bool or a name switch would have to be
        // generated as something else entirely, so it is reported here rather than
        // emitted as an uncompilable C# switch.
        if (!expression.Type.IsError && !expression.Type.IsIntegral)
        {
            SemanticError($"Switch requires an integer value, not '{expression.Type.DisplayName}'", @switch.Span);
        }

        List<ZSharpBoundSwitchCase> cases = [];
        HashSet<long> seen = [];
        bool hasDefault = false;

        scope.Enter();
        m_switchDepth++;

        foreach (var switchCase in @switch.Cases)
        {
            ZSharpBoundLiteral? value = null;

            if (switchCase.Value == null)
            {
                if (hasDefault)
                    SemanticError("A switch can only have one default block", switchCase.Span);

                hasDefault = true;
            }
            else if (!m_constants.TryEvaluate(switchCase.Value, out ZSharpConstantValue? constant, out string? error) ||
                     constant == null)
            {
                SemanticError(error ?? "A case value must be a constant", switchCase.Value.Span);
            }
            else if (constant.Kind != ZSharpConstantValue.ValueKind.Integer)
            {
                // A fractional or textual case value would be truncated to fit the
                // switch type silently, which changes behavior without a word.
                SemanticError("A case value must be an integer constant", switchCase.Value.Span);
            }
            else if (!CaseValueFits(constant.Integer, expression.Type))
            {
                SemanticError(
                    $"Case value {constant.Integer} does not fit the switch type '{expression.Type.DisplayName}'",
                    switchCase.Value.Span);
            }
            else
            {
                value = ZSharpBoundLiteral.FromInteger(constant.Integer, switchCase.Value.Span);

                if (!seen.Add(value.Integer))
                    SemanticError($"Duplicate case value {value.Integer}", switchCase.Value.Span);
            }

            List<ZSharpBoundStatement> statements = [];
            foreach (var statement in switchCase.Statements)
                statements.Add(BindStatement(statement, scope, selfClass, inStatic));

            cases.Add(new ZSharpBoundSwitchCase(value, statements, switchCase.Span));
        }

        m_switchDepth--;
        scope.Exit();

        return new ZSharpBoundSwitch(expression, cases, @switch.Span);
    }

    /// <summary>Whether a folded case value is representable in the switch type.</summary>
    private static bool CaseValueFits(long value, ZSharpTypeInfo switchType) => switchType.Kind switch
    {
        ZSharpTypeKind.Int => value is >= int.MinValue and <= int.MaxValue,

        // A uint switch accepts the wrapped hex spelling too: 0xFFFFFFFF is folded
        // to -1 by the literal parser and written back as an unsigned constant.
        ZSharpTypeKind.Uint => value is >= int.MinValue and <= uint.MaxValue,
        _ => true
    };

    private ZSharpBoundReturn BindReturn(ZSharpReturnStatement @return, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        if (@return.Value == null)
        {
            // A state block that just stops counts as "the frame advanced", which
            // is what ZDoom does for a bare return in state code.
            if (m_inStateCode)
                return new ZSharpBoundReturn(ZSharpBoundLiteral.FromBoolean(true, @return.Span), @return.Span);

            if (!m_returnType.IsVoid && !m_returnType.IsError)
                SemanticError($"This function must return a value of type '{m_returnType.DisplayName}'", @return.Span);

            return new ZSharpBoundReturn(null, @return.Span);
        }

        ZSharpBoundExpression value = BindExpression(@return.Value, scope, selfClass, inStatic);

        if (m_returnType.IsVoid)
        {
            SemanticError("A void function cannot return a value", @return.Span);
            return new ZSharpBoundReturn(value, @return.Span);
        }

        // A struct value always exists, so returning null would hand the caller an object the
        // first field read faults on.
        if (value.Type.IsNull && m_returnType.IsClass && m_returnType.Class is { IsValueStruct: true } valueStruct)
        {
            SemanticError($"'{valueStruct.Name}' is a value, so a function cannot return null for it", @return.Span);
            return new ZSharpBoundReturn(value, @return.Span);
        }

        if (!value.Type.IsError && !m_returnType.IsError &&
            !ZSharpConversions.CanImplicitlyConvert(value.Type, m_returnType))
        {
            SemanticError(
                $"Cannot return '{value.Type.DisplayName}' from a function that returns '{m_returnType.DisplayName}'",
                @return.Span);
        }
        else
        {
            value = Coerce(value, m_returnType, @return.Span);
        }

        return new ZSharpBoundReturn(value, @return.Span);
    }
}
