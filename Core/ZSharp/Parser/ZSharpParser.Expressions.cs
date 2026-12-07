using System.Collections.Generic;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Diagnostics;
using Cerulion.ZSharp.Lexer;

namespace Cerulion.ZSharp.Parser;

/// <summary>
/// Expression parsing for member bodies, local declarations and the constant
/// positions that were previously handled by a dedicated constant parser.
/// </summary>
public sealed partial class ZSharpParser
{
    /// <summary>
    /// Nesting limit for expressions. Mod content is untrusted and deeply nested
    /// input is the only way it can reach a stack overflow, which .NET cannot
    /// catch, so the recursion is bounded and reports a normal diagnostic.
    /// </summary>
    private const int MaxExpressionDepth = 64;

    private int m_expressionDepth;

    /// <summary>
    /// Parses one expression. On failure the cursor is restored, so callers can
    /// retry with a different interpretation.
    /// </summary>
    private bool TryParseExpression(out ZSharpExpression? expression, out ZSharpParseError error)
    {
        error = default;
        expression = null;

        int start = m_reader.Save();
        m_expressionDepth = 0;

        ZSharpExpression? result = ParseAssignment(ref error);
        if (result == null)
        {
            m_reader.Restore(start);
            return false;
        }

        expression = result;
        return true;
    }

    /// <summary>
    /// Parses an expression and reports a diagnostic when it cannot. Returns
    /// null after reporting, which callers treat as a recoverable member error.
    /// </summary>
    private ZSharpExpression? ParseExpressionOrReport(string expected)
    {
        if (TryParseExpression(out ZSharpExpression? expression, out ZSharpParseError error))
            return expression;

        if (error.IsValid)
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken, error.Message, error.Span);
        else
            m_diagnostics.Error(ZSharpDiagnosticCode.UnexpectedToken,
                $"Expected {expected}, got {Describe(m_reader.Current)}", m_reader.Current.Span);

        return null;
    }

    private static readonly string[] AssignmentOperators =
    [
        "=", "+=", "-=", "*=", "/=", "%=", "&=", "|=", "^=", "<<=", ">>="
    ];

    private ZSharpExpression? ParseAssignment(ref ZSharpParseError error)
    {
        if (m_expressionDepth > MaxExpressionDepth)
        {
            error = new ZSharpParseError("Expression is nested too deeply", m_reader.Current.Span);
            return null;
        }

        m_expressionDepth++;
        try
        {
            ZSharpExpression? left = ParseConditional(ref error);
            if (left == null)
                return null;

            foreach (string op in AssignmentOperators)
            {
                if (!m_reader.Current.IsSymbol(op))
                    continue;

                ZSharpToken operatorToken = m_reader.Advance();
                ZSharpExpression? value = ParseAssignment(ref error);
                if (value == null)
                {
                    if (!error.IsValid)
                    {
                        error = new ZSharpParseError($"Expected an expression after '{op}'", operatorToken.Span);
                    }

                    return null;
                }

                return new ZSharpAssignmentExpression(op, left, value, operatorToken.Span);
            }

            return left;
        }
        finally
        {
            m_expressionDepth--;
        }
    }

    private ZSharpExpression? ParseConditional(ref ZSharpParseError error)
    {
        ZSharpExpression? condition = ParseBinary(1, ref error);
        if (condition == null)
            return null;

        if (!m_reader.TryConsumeSymbol("?"))
            return condition;

        ZSharpExpression? whenTrue = ParseAssignment(ref error);
        if (whenTrue == null)
        {
            if (!error.IsValid)
                error = new ZSharpParseError("Expected an expression after '?'", m_reader.Current.Span);

            return null;
        }

        if (!m_reader.TryConsumeSymbol(":"))
        {
            error = new ZSharpParseError("Expected ':' in a conditional expression", m_reader.Current.Span);
            return null;
        }

        ZSharpExpression? whenFalse = ParseAssignment(ref error);
        if (whenFalse == null)
        {
            if (!error.IsValid)
                error = new ZSharpParseError("Expected an expression after ':'", m_reader.Current.Span);

            return null;
        }

        return new ZSharpConditionalExpression(condition, whenTrue, whenFalse, condition.Span);
    }

    private static string? BinaryOperatorOf(ZSharpToken token)
    {
        if (token.Kind != ZSharpTokenKind.Symbol)
            return null;

        return token.Text switch
        {
            "||" or "&&" or "|" or "^" or "&" or "==" or "!=" or "<" or "<=" or ">" or ">=" or
                "<<" or ">>" or "+" or "-" or ".." or "*" or "/" or "%" => token.Text,
            _ => null
        };
    }

    private static int PrecedenceOf(string op) => op switch
    {
        "||" => 1,
        "&&" => 2,
        "|" => 3,
        "^" => 4,
        "&" => 5,
        "==" or "!=" => 6,
        "<" or "<=" or ">" or ">=" => 7,
        "<<" or ">>" => 8,
        "+" or "-" or ".." => 9,
        "*" or "/" or "%" => 10,
        _ => 0
    };

    private ZSharpExpression? ParseBinary(int minimumPrecedence, ref ZSharpParseError error)
    {
        ZSharpExpression? left = ParseCast(ref error);
        if (left == null)
            return null;

        while (true)
        {
            string? op = BinaryOperatorOf(m_reader.Current);
            if (op == null)
                break;

            int precedence = PrecedenceOf(op);
            if (precedence < minimumPrecedence)
                break;

            ZSharpToken operatorToken = m_reader.Advance();
            ZSharpExpression? right = ParseBinary(precedence + 1, ref error);
            if (right == null)
            {
                if (!error.IsValid)
                    error = new ZSharpParseError($"Expected an expression after '{op}'", operatorToken.Span);

                return null;
            }

            left = new ZSharpBinaryExpression(op, left, right, operatorToken.Span);
        }

        return left;
    }

    private ZSharpExpression? ParseCast(ref ZSharpParseError error)
    {
        ZSharpExpression? operand = ParseUnary(ref error);
        if (operand == null)
            return null;

        while (true)
        {
            if (!m_reader.Current.IsIdentifier("as") && !m_reader.Current.IsIdentifier("is"))
                break;

            ZSharpToken keywordToken = m_reader.Advance();

            // "x is Actor" checks a class, and ZScript also allows the string form
            // "x is \"Inventory\"".
            if (keywordToken.IsIdentifier("is"))
            {
                string? target = null;
                if (m_reader.Current.Kind == ZSharpTokenKind.String)
                    target = m_reader.Advance().Text;
                else if (m_reader.Current.Kind == ZSharpTokenKind.Identifier)
                    target = m_reader.Advance().Text;

                if (target == null)
                {
                    error = new ZSharpParseError("Expected a class name after 'is'", m_reader.Current.Span);
                    return null;
                }

                operand = new ZSharpIsExpression(operand, target, keywordToken.Span);
                continue;
            }

            ZSharpTypeName? type = ParseTypeName();
            if (type == null)
            {
                error = new ZSharpParseError($"Expected a type name after '{keywordToken.Text}'", m_reader.Current.Span);
                return null;
            }

            operand = new ZSharpCastExpression(type, operand, keywordToken.Span);
        }

        return operand;
    }

    private ZSharpExpression? ParseUnary(ref ZSharpParseError error)
    {
        if (m_expressionDepth > MaxExpressionDepth)
        {
            error = new ZSharpParseError("Expression is nested too deeply", m_reader.Current.Span);
            return null;
        }

        m_expressionDepth++;
        try
        {
            return ParseUnaryCore(ref error);
        }
        finally
        {
            m_expressionDepth--;
        }
    }

    private ZSharpExpression? ParseUnaryCore(ref ZSharpParseError error)
    {
        ZSharpToken token = m_reader.Current;
        if (token.Kind == ZSharpTokenKind.Symbol)
        {
            switch (token.Text)
            {
                case "-":
                case "+":
                case "!":
                case "~":
                    {
                        m_reader.Advance();
                        ZSharpExpression? operand = ParseUnary(ref error);
                        if (operand == null)
                            return null;

                        return new ZSharpUnaryExpression(token.Text, operand, false, token.Span);
                    }
                case "++":
                case "--":
                    {
                        m_reader.Advance();
                        ZSharpExpression? operand = ParseUnary(ref error);
                        if (operand == null)
                            return null;

                        return new ZSharpUnaryExpression(token.Text, operand, false, token.Span);
                    }
            }
        }

        return ParsePostfix(ref error);
    }

    private ZSharpExpression? ParsePostfix(ref ZSharpParseError error)
    {
        ZSharpExpression? expression = ParsePrimary(ref error);
        if (expression == null)
            return null;

        while (true)
        {
            ZSharpToken token = m_reader.Current;

            if (token.IsSymbol("."))
            {
                m_reader.Advance();
                string? member = ConsumeIdentifierOrNull();
                if (member == null)
                {
                    error = new ZSharpParseError("Expected a member name after '.'", m_reader.Current.Span);
                    return null;
                }

                expression = new ZSharpMemberExpression(expression, member, token.Span);
                continue;
            }

            if (token.IsSymbol("("))
            {
                m_reader.Advance();
                List<ZSharpExpression> arguments = [];

                if (!m_reader.Current.IsSymbol(")"))
                {
                    while (true)
                    {
                        ZSharpExpression? argument = ParseAssignment(ref error);
                        if (argument == null)
                        {
                            if (!error.IsValid)
                            {
                                error = new ZSharpParseError("Expected an argument expression",
                                    m_reader.Current.Span);
                            }

                            return null;
                        }

                        arguments.Add(argument);
                        if (!m_reader.TryConsumeSymbol(","))
                            break;
                    }
                }

                if (!m_reader.TryConsumeSymbol(")"))
                {
                    error = new ZSharpParseError("Expected ')' after the arguments", m_reader.Current.Span);
                    return null;
                }

                expression = new ZSharpCallExpression(expression, arguments, token.Span);
                continue;
            }

            if (token.IsSymbol("["))
            {
                m_reader.Advance();
                ZSharpExpression? index = ParseAssignment(ref error);
                if (index == null)
                {
                    if (!error.IsValid)
                        error = new ZSharpParseError("Expected an index expression", m_reader.Current.Span);

                    return null;
                }

                if (!m_reader.TryConsumeSymbol("]"))
                {
                    error = new ZSharpParseError("Expected ']' after the index", token.Span);
                    return null;
                }

                expression = new ZSharpIndexExpression(expression, index, token.Span);
                continue;
            }

            if (token.IsSymbol("++") || token.IsSymbol("--"))
            {
                m_reader.Advance();
                expression = new ZSharpUnaryExpression(token.Text, expression, true, token.Span);
                continue;
            }

            break;
        }

        return expression;
    }

    private ZSharpExpression? ParsePrimary(ref ZSharpParseError error)
    {
        ZSharpToken token = m_reader.Current;

        switch (token.Kind)
        {
            case ZSharpTokenKind.Integer:
                m_reader.Advance();
                return new ZSharpLiteralExpression(ZSharpLiteralExpression.LiteralKind.Integer, token.Text,
                    ZSharpConstantEvaluator.ParseIntegerLiteral(token.Text), 0, false, token.Span);
            case ZSharpTokenKind.Float:
                {
                    m_reader.Advance();
                    double real = double.TryParse(token.Text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double parsed) ? parsed : 0;
                    return new ZSharpLiteralExpression(ZSharpLiteralExpression.LiteralKind.Float, token.Text, 0, real,
                        false, token.Span);
                }
            case ZSharpTokenKind.String:
                m_reader.Advance();
                return new ZSharpLiteralExpression(ZSharpLiteralExpression.LiteralKind.String, token.Text, 0, 0,
                    false, token.Span);
            case ZSharpTokenKind.Identifier:
                return ParseIdentifierExpression(ref error);
            case ZSharpTokenKind.Symbol when token.Text == "(":
                {
                    if (m_expressionDepth > MaxExpressionDepth)
                    {
                        error = new ZSharpParseError("Expression is nested too deeply", token.Span);
                        return null;
                    }

                    m_reader.Advance();
                    m_expressionDepth++;
                    ZSharpExpression? inner = ParseAssignment(ref error);

                    // A comma after the first value makes this a vector literal rather
                    // than a parenthesized expression: (x, y) is a Vector2 and (x, y, z)
                    // a Vector3. ZScript has no comma operator, so this cannot be
                    // anything else.
                    List<ZSharpExpression>? elements = null;
                    if (inner != null && m_reader.Current.IsSymbol(","))
                    {
                        elements = [inner];
                        while (m_reader.TryConsumeSymbol(","))
                        {
                            ZSharpExpression? element = ParseAssignment(ref error);
                            if (element == null)
                            {
                                m_expressionDepth--;
                                if (!error.IsValid)
                                {
                                    error = new ZSharpParseError("Expected a vector component",
                                        m_reader.Current.Span);
                                }

                                return null;
                            }

                            elements.Add(element);
                        }
                    }

                    m_expressionDepth--;

                    if (inner == null)
                        return null;

                    if (!m_reader.TryConsumeSymbol(")"))
                    {
                        error = new ZSharpParseError("Expected ')'", token.Span);
                        return null;
                    }

                    if (elements == null)
                        return inner;

                    if (elements.Count is not (2 or 3))
                    {
                        error = new ZSharpParseError(
                            $"A vector literal needs 2 or 3 components, not {elements.Count}", token.Span);
                        return null;
                    }

                    return new ZSharpVectorExpression(elements, token.Span);
                }
        }

        error = new ZSharpParseError($"Expected an expression, got {Describe(token)}", token.Span);
        return null;
    }

    private ZSharpExpression? ParseIdentifierExpression(ref ZSharpParseError error)
    {
        ZSharpToken token = m_reader.Advance();

        if (token.IsIdentifier("true"))
            return new ZSharpLiteralExpression(ZSharpLiteralExpression.LiteralKind.Boolean, "true", 1, 1, true, token.Span);

        if (token.IsIdentifier("false"))
            return new ZSharpLiteralExpression(ZSharpLiteralExpression.LiteralKind.Boolean, "false", 0, 0, false, token.Span);

        if (token.IsIdentifier("null"))
            return new ZSharpLiteralExpression(ZSharpLiteralExpression.LiteralKind.Null, "null", 0, 0, false, token.Span);

        if (token.IsIdentifier("self"))
            return new ZSharpSelfExpression(token.Span);

        if (token.IsIdentifier("super"))
            return new ZSharpSuperExpression(token.Span);

        if (token.IsIdentifier("new"))
        {
            error = new ZSharpParseError("'new' is not supported yet", token.Span);
            return null;
        }

        return new ZSharpNameExpression(token.Text, token.Span);
    }

    /// <summary>
    /// Reads a type name, which the semantic layer resolves. Returns null without
    /// reporting when the cursor is not on an identifier.
    /// </summary>
    private ZSharpTypeName? ParseTypeName()
    {
        if (m_reader.Current.Kind != ZSharpTokenKind.Identifier)
            return null;

        ZSharpToken token = m_reader.Advance();
        return new ZSharpTypeName(token.Text, token.Span);
    }

    private string? ConsumeIdentifierOrNull() =>
        m_reader.Current.Kind == ZSharpTokenKind.Identifier ? m_reader.Advance().Text : null;

    /// <summary>
    /// True when the token can start a value in a property or action argument
    /// list. Anything else is treated as plain text, which is how keywords such
    /// as <c>Add</c> in <c>RenderStyle Add</c> keep working.
    /// </summary>
    private bool CanStartValue()
    {
        ZSharpToken token = m_reader.Current;
        if (token.Kind is ZSharpTokenKind.Integer or ZSharpTokenKind.Float or ZSharpTokenKind.String or
            ZSharpTokenKind.Identifier)
        {
            return true;
        }

        return token.Kind == ZSharpTokenKind.Symbol && token.Text is "(" or "-" or "+" or "!" or "~";
    }
}
