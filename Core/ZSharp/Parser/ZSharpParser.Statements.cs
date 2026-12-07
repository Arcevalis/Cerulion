using System.Collections.Generic;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Lexer;

namespace Cerulion.ZSharp.Parser;

/// <summary>
/// Statement parsing for function bodies.
/// </summary>
public sealed partial class ZSharpParser
{
    /// <summary>
    /// Nesting limit for statements. Like expressions, deeply nested input is the
    /// only way mod content can reach a stack overflow, so the recursion is
    /// bounded and reports a normal diagnostic.
    /// </summary>
    private const int MaxStatementDepth = 128;

    private int m_statementDepth;

    private static readonly HashSet<string> LocalTypeKeywords = new(System.StringComparer.OrdinalIgnoreCase)
    {
        "int", "uint", "float", "double", "bool", "string", "name", "vector2", "vector3", "vector4"
    };

    /// <summary>
    /// Parses a <c>{ ... }</c> block. The opening brace must be current.
    /// </summary>
    private ZSharpBlockStatement ParseBlock()
    {
        ZSharpToken braceToken = m_reader.Current;
        ExpectSymbol("{");

        List<ZSharpStatement> statements = [];
        while (!m_reader.Done && !m_reader.Current.IsSymbol("}"))
        {
            int before = m_reader.Index;
            ZSharpStatement? statement = ParseStatement();
            if (statement != null)
                statements.Add(statement);

            // Never stall on a token the statement parser could not consume.
            if (m_reader.Index == before)
                m_reader.Advance();
        }

        ExpectSymbol("}");
        return new ZSharpBlockStatement(statements, braceToken.Span);
    }

    private ZSharpStatement? ParseStatement()
    {
        if (m_statementDepth >= MaxStatementDepth)
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                $"Statements are nested more than {MaxStatementDepth} deep", m_reader.Current.Span);
            SkipToStatementEnd();
            return null;
        }

        m_statementDepth++;
        try
        {
            return ParseStatementCore();
        }
        finally
        {
            m_statementDepth--;
        }
    }

    private ZSharpStatement? ParseStatementCore()
    {
        ZSharpToken token = m_reader.Current;

        if (token.IsSymbol("{"))
            return ParseBlock();

        if (token.IsSymbol(";"))
        {
            m_reader.Advance();
            return new ZSharpEmptyStatement(token.Span);
        }

        if (token.Kind != ZSharpTokenKind.Identifier)
            return ParseExpressionStatement();

        switch (token.Text.ToLowerInvariant())
        {
            case "if":
                return ParseIfStatement();
            case "while":
                return ParseWhileStatement();
            case "do":
                return ParseDoWhileStatement();
            case "for":
                return ParseForStatement();
            case "switch":
                return ParseSwitchStatement();
            case "break":
                m_reader.Advance();
                ExpectSymbol(";");
                return new ZSharpBreakStatement(token.Span);
            case "continue":
                m_reader.Advance();
                ExpectSymbol(";");
                return new ZSharpContinueStatement(token.Span);
            case "return":
                return ParseReturnStatement();
            case "let":
                return ParseLocalDeclaration(expectSemicolon: true);
            case "case":
            case "default":
            case "else":
                // Stray keyword. Report and consume so the surrounding block can
                // keep going instead of looping on the same token.
                m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                    $"Unexpected '{token.Text}' outside of the statement that allows it", token.Span);
                m_reader.Advance();
                SkipToStatementEnd();
                return null;
        }

        if (IsLocalDeclaration())
            return ParseLocalDeclaration(expectSemicolon: true);

        return ParseExpressionStatement();
    }

    private bool IsLocalDeclaration()
    {
        ZSharpToken token = m_reader.Current;
        if (token.Kind != ZSharpTokenKind.Identifier)
            return false;

        if (token.IsIdentifier("let"))
            return true;

        // A primitive type keyword is always a declaration. A class typed local
        // is only detectable by the name that follows, and two consecutive
        // identifiers are not otherwise valid at the start of a statement.
        return LocalTypeKeywords.Contains(token.Text) || m_reader.Peek(1).Kind == ZSharpTokenKind.Identifier;
    }

    private ZSharpStatement? ParseLocalDeclaration(bool expectSemicolon)
    {
        ZSharpToken startToken = m_reader.Current;
        ZSharpTypeName? type = null;

        if (startToken.IsIdentifier("let"))
        {
            m_reader.Advance();
        }
        else
        {
            type = ParseTypeName();
            if (type == null)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                    $"Expected a type, got {Describe(m_reader.Current)}", m_reader.Current.Span);
                return null;
            }
        }

        List<ZSharpStatement> declarations = [];

        while (true)
        {
            ZSharpToken nameToken = m_reader.Current;
            string? name = ConsumeIdentifierOrNull();
            if (name == null)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                    $"Expected a variable name, got {Describe(nameToken)}", nameToken.Span);
                SkipToStatementEnd();
                return null;
            }

            // "String names[] = {...}" is a fixed size array local. The brackets
            // carry no size in ZScript; the initializer list is the length.
            bool isArray = false;
            if (m_reader.Current.IsSymbol("["))
            {
                m_reader.Advance();
                if (!ExpectSymbol("]"))
                {
                    SkipToStatementEnd();
                    return null;
                }

                if (type == null)
                {
                    m_diagnostics.Error(ZSharpDiagnosticCode.SemanticError,
                        $"Array local '{name}' needs an element type", nameToken.Span);
                    SkipToStatementEnd();
                    return null;
                }

                isArray = true;
            }

            ZSharpExpression? initializer = null;
            if (m_reader.TryConsumeSymbol("="))
            {
                initializer = isArray
                    ? ParseArrayInitializer()
                    : ParseExpressionOrReport("a value after '='");
            }

            if (initializer == null && type == null)
            {
                m_diagnostics.Error(ZSharpDiagnosticCode.NonConstantExpression,
                    $"'let {name}' requires an initializer to infer its type", nameToken.Span);
                SkipToStatementEnd();
                return null;
            }

            declarations.Add(new ZSharpLocalDeclarationStatement(type, name, initializer, startToken.Span, isArray));

            // "int a = 0, b = 1;" declares several locals. A let has no list form.
            if (type == null || !m_reader.TryConsumeSymbol(","))
                break;
        }

        if (expectSemicolon && !m_reader.TryConsumeSymbol(";"))
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                $"Expected ';' after the declaration, got {Describe(m_reader.Current)}", m_reader.Current.Span);
            SkipToStatementEnd();
        }

        return declarations.Count == 1 ? declarations[0] : new ZSharpBlockStatement(declarations, startToken.Span);
    }

    /// <summary>
    /// The <c>{ a, b, c }</c> initializer of an array local. A trailing comma is
    /// allowed, which is how mods format a long list.
    /// </summary>
    private ZSharpArrayInitializerExpression ParseArrayInitializer()
    {
        ZSharpToken start = m_reader.Current;
        if (!ExpectSymbol("{"))
        {
            SkipToStatementEnd();
            return new ZSharpArrayInitializerExpression([], start.Span);
        }

        List<ZSharpExpression> elements = [];

        while (!m_reader.Current.IsSymbol("}") && m_reader.Current.Kind != ZSharpTokenKind.EndOfFile)
        {
            ZSharpExpression? element = ParseExpressionOrReport("an array element");
            if (element != null)
                elements.Add(element);

            if (!m_reader.TryConsumeSymbol(","))
                break;
        }

        if (!ExpectSymbol("}"))
        {
            SkipToStatementEnd();
            return new ZSharpArrayInitializerExpression(elements, start.Span);
        }

        return new ZSharpArrayInitializerExpression(elements, start.Span);
    }

    private ZSharpIfStatement? ParseIfStatement()
    {
        ZSharpToken token = m_reader.Advance();
        if (!ExpectSymbol("("))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpExpression? condition = ParseExpressionOrReport("a condition");
        if (!ExpectSymbol(")"))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpStatement? thenStatement = ParseStatement();
        ZSharpStatement? elseStatement = null;

        if (m_reader.Current.IsIdentifier("else"))
        {
            m_reader.Advance();
            elseStatement = ParseStatement();
        }

        if (condition == null)
            return null;

        return new ZSharpIfStatement(condition, thenStatement ?? new ZSharpEmptyStatement(token.Span), elseStatement,
            token.Span);
    }

    private ZSharpWhileStatement? ParseWhileStatement()
    {
        ZSharpToken token = m_reader.Advance();
        if (!ExpectSymbol("("))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpExpression? condition = ParseExpressionOrReport("a condition");
        if (!ExpectSymbol(")"))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpStatement? body = ParseStatement();
        if (condition == null)
            return null;

        return new ZSharpWhileStatement(condition, body ?? new ZSharpEmptyStatement(token.Span), token.Span);
    }

    private ZSharpDoWhileStatement? ParseDoWhileStatement()
    {
        ZSharpToken token = m_reader.Advance();
        ZSharpStatement? body = ParseStatement();

        if (!m_reader.Current.IsIdentifier("while"))
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                $"Expected 'while' after a do body, got {Describe(m_reader.Current)}", m_reader.Current.Span);
            SkipToStatementEnd();
            return null;
        }

        m_reader.Advance();
        if (!ExpectSymbol("("))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpExpression? condition = ParseExpressionOrReport("a condition");
        ExpectSymbol(")");
        m_reader.TryConsumeSymbol(";");

        if (condition == null)
            return null;

        return new ZSharpDoWhileStatement(body ?? new ZSharpEmptyStatement(token.Span), condition, token.Span);
    }

    private ZSharpForStatement? ParseForStatement()
    {
        ZSharpToken token = m_reader.Advance();
        if (!ExpectSymbol("("))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpStatement? initializer = null;
        if (!m_reader.Current.IsSymbol(";"))
        {
            initializer = IsLocalDeclaration()
                ? ParseLocalDeclaration(expectSemicolon: false)
                : ParseExpressionStatement(expectSemicolon: false);
        }

        if (!ExpectSymbol(";"))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpExpression? condition = null;
        if (!m_reader.Current.IsSymbol(";"))
            condition = ParseExpressionOrReport("a for condition");

        if (!ExpectSymbol(";"))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpExpression? iterator = null;
        if (!m_reader.Current.IsSymbol(")"))
            iterator = ParseExpressionOrReport("a for iterator");

        if (!ExpectSymbol(")"))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpStatement? body = ParseStatement();
        return new ZSharpForStatement(initializer, condition, iterator, body ?? new ZSharpEmptyStatement(token.Span),
            token.Span);
    }

    private ZSharpSwitchStatement? ParseSwitchStatement()
    {
        ZSharpToken token = m_reader.Advance();
        if (!ExpectSymbol("("))
        {
            SkipToStatementEnd();
            return null;
        }

        ZSharpExpression? expression = ParseExpressionOrReport("a switch value");
        if (!ExpectSymbol(")"))
        {
            SkipToStatementEnd();
            return null;
        }

        if (!ExpectSymbol("{"))
            return null;

        List<ZSharpSwitchCase> cases = [];
        ZSharpSwitchCase? current = null;

        while (!m_reader.Done && !m_reader.Current.IsSymbol("}"))
        {
            int before = m_reader.Index;
            ZSharpToken caseToken = m_reader.Current;

            if (caseToken.IsIdentifier("case"))
            {
                m_reader.Advance();
                ZSharpExpression? value = ParseExpressionOrReport("a case value");
                if (!m_reader.TryConsumeSymbol(":"))
                {
                    m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                        $"Expected ':' after a case value, got {Describe(m_reader.Current)}", m_reader.Current.Span);
                    SkipToStatementEnd();
                }

                if (value == null)
                    continue;

                current = new ZSharpSwitchCase(value, caseToken.Span);
                cases.Add(current);
            }
            else if (caseToken.IsIdentifier("default") && m_reader.Peek(1).IsSymbol(":"))
            {
                m_reader.Advance();
                m_reader.Advance();
                current = new ZSharpSwitchCase(null, caseToken.Span);
                cases.Add(current);
            }
            else
            {
                if (current == null)
                {
                    m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                        "Statements in a switch must be inside a case or default block", caseToken.Span);
                    SkipToStatementEnd();
                    if (m_reader.Index == before)
                        m_reader.Advance();

                    continue;
                }

                ZSharpStatement? statement = ParseStatement();
                if (statement != null)
                    current.Statements.Add(statement);
            }

            if (m_reader.Index == before)
                m_reader.Advance();
        }

        ExpectSymbol("}");

        if (expression == null)
            return null;

        return new ZSharpSwitchStatement(expression, cases, token.Span);
    }

    private ZSharpReturnStatement? ParseReturnStatement()
    {
        ZSharpToken token = m_reader.Advance();

        ZSharpExpression? value = null;
        if (!m_reader.Current.IsSymbol(";"))
            value = ParseExpressionOrReport("a return value");

        if (!m_reader.TryConsumeSymbol(";"))
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                $"Expected ';' after a return statement, got {Describe(m_reader.Current)}", m_reader.Current.Span);
            SkipToStatementEnd();
        }

        return new ZSharpReturnStatement(value, token.Span);
    }

    private ZSharpExpressionStatement? ParseExpressionStatement(bool expectSemicolon = true)
    {
        ZSharpToken startToken = m_reader.Current;
        ZSharpExpression? expression = ParseExpressionOrReport("a statement");

        if (expectSemicolon && !m_reader.TryConsumeSymbol(";"))
        {
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                $"Expected ';' after the statement, got {Describe(m_reader.Current)}", m_reader.Current.Span);
            SkipToStatementEnd();
        }

        return expression == null ? null : new ZSharpExpressionStatement(expression, startToken.Span);
    }

    /// <summary>
    /// Skips the rest of a broken statement, stopping before a closing brace so
    /// the enclosing block can finish.
    /// </summary>
    private void SkipToStatementEnd()
    {
        int depth = 0;
        while (!m_reader.Done)
        {
            ZSharpToken token = m_reader.Current;
            if (token.IsSymbol("(") || token.IsSymbol("["))
            {
                depth++;
            }
            else if (token.IsSymbol(")") || token.IsSymbol("]"))
            {
                if (depth > 0)
                    depth--;
            }
            else if (token.IsSymbol("{"))
            {
                SkipBalanced("{", "}");
                if (depth == 0)
                    return;

                continue;
            }
            else if (token.IsSymbol("}"))
            {
                return;
            }
            else if (token.IsSymbol(";") && depth == 0)
            {
                m_reader.Advance();
                return;
            }

            m_reader.Advance();
        }
    }
}
