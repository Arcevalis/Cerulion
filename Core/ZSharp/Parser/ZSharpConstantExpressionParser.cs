using System;
using System.Collections.Generic;
using System.Globalization;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Lexer;

namespace Cerulion.ZSharp.Parser;

/// <summary>
/// Evaluates the subset of ZScript expressions that can appear in
/// <c>const</c>, <c>enum</c> and <c>default</c> positions. Anything that
/// depends on runtime state is rejected, and the caller falls back to treating
/// the text literally (which is how properties such as
/// <c>RenderStyle Add</c> work).
/// </summary>
public sealed class ZSharpConstantExpressionParser(
    ZSharpTokenReader reader,
    Func<string, ZSharpConstantValue?> lookup,
    Action<string, ZSharpSpan> onError)
{
    /// <summary>
    /// Nesting limit for constant expressions. Deeply nested input is the only
    /// way mod content can reach a stack overflow, which .NET cannot catch, so
    /// the recursion is bounded and reports a normal diagnostic instead.
    /// </summary>
    private const int MaxDepth = 64;

    private readonly ZSharpTokenReader m_reader = reader;
    private readonly Func<string, ZSharpConstantValue?> m_lookup = lookup;
    private readonly Action<string, ZSharpSpan> m_onError = onError;

    /// <summary>
    /// Attempts to read one constant expression. On failure the cursor is left
    /// where it started so the caller can read the tokens as plain text.
    /// </summary>
    public bool TryParse(out ZSharpConstantValue? value)
    {
        int start = m_reader.Save();
        value = ParseBinary(0, 0);
        if (value == null)
        {
            m_reader.Restore(start);
            return false;
        }

        return true;
    }

    private ZSharpConstantValue? ParseBinary(int minimumPrecedence, int depth)
    {
        if (depth > MaxDepth)
        {
            m_onError("Constant expression is nested too deeply", m_reader.Current.Span);
            return null;
        }

        ZSharpConstantValue? left = ParseUnary(depth);
        if (left == null)
            return null;

        while (true)
        {
            string? op = CurrentBinaryOperator();
            if (op == null)
                break;

            int precedence = PrecedenceOf(op);
            if (precedence < minimumPrecedence)
                break;

            ZSharpToken token = m_reader.Advance();
            ZSharpConstantValue? right = ParseBinary(precedence + 1, depth + 1);
            if (right == null)
            {
                m_onError($"Expected an expression after '{op}'", token.Span);
                return null;
            }

            left = Apply(op, left, right, token.Span);
            if (left == null)
                return null;
        }

        return left;
    }

    private string? CurrentBinaryOperator()
    {
        ZSharpToken token = m_reader.Current;
        if (token.Kind != ZSharpTokenKind.Symbol)
            return null;

        return token.Text switch
        {
            "||" or "&&" or "|" or "^" or "&" or "==" or "!=" or "<" or "<=" or ">" or ">=" or
                "<<" or ">>" or "+" or "-" or "*" or "/" or "%" => token.Text,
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
        "+" or "-" => 9,
        "*" or "/" or "%" => 10,
        _ => 0
    };

    private ZSharpConstantValue? Apply(string op, ZSharpConstantValue left, ZSharpConstantValue right, ZSharpSpan span)
    {
        if (op == "+" && (left.Kind == ZSharpConstantValue.ValueKind.String || right.Kind == ZSharpConstantValue.ValueKind.String))
            return ZSharpConstantValue.FromString(left.ToString() + right.ToString());

        if (!left.IsNumeric || !right.IsNumeric)
        {
            m_onError($"Operator '{op}' cannot be applied to non numeric values", span);
            return null;
        }

        bool useDouble = left.Kind == ZSharpConstantValue.ValueKind.Double || right.Kind == ZSharpConstantValue.ValueKind.Double;
        if (useDouble)
        {
            double a = left.AsDouble();
            double b = right.AsDouble();
            return op switch
            {
                "+" => ZSharpConstantValue.FromDouble(a + b),
                "-" => ZSharpConstantValue.FromDouble(a - b),
                "*" => ZSharpConstantValue.FromDouble(a * b),
                "/" => b == 0 ? DivideByZero(span) : ZSharpConstantValue.FromDouble(a / b),
                "%" => b == 0 ? DivideByZero(span) : ZSharpConstantValue.FromDouble(a % b),
                "<" => ZSharpConstantValue.FromBoolean(a < b),
                "<=" => ZSharpConstantValue.FromBoolean(a <= b),
                ">" => ZSharpConstantValue.FromBoolean(a > b),
                ">=" => ZSharpConstantValue.FromBoolean(a >= b),
                "==" => ZSharpConstantValue.FromBoolean(a == b),
                "!=" => ZSharpConstantValue.FromBoolean(a != b),
                _ => IntegerOnly(op, span)
            };
        }

        unchecked
        {
            int a = (int)left.AsDouble();
            int b = (int)right.AsDouble();
            return op switch
            {
                "+" => ZSharpConstantValue.FromInteger(a + b),
                "-" => ZSharpConstantValue.FromInteger(a - b),
                "*" => ZSharpConstantValue.FromInteger(a * b),
                "/" => b == 0 ? DivideByZero(span) : ZSharpConstantValue.FromInteger(a / b),
                "%" => b == 0 ? DivideByZero(span) : ZSharpConstantValue.FromInteger(a % b),
                "<<" => ZSharpConstantValue.FromInteger(a << (b & 31)),
                ">>" => ZSharpConstantValue.FromInteger(a >> (b & 31)),
                "&" => ZSharpConstantValue.FromInteger(a & b),
                "|" => ZSharpConstantValue.FromInteger(a | b),
                "^" => ZSharpConstantValue.FromInteger(a ^ b),
                "&&" => ZSharpConstantValue.FromBoolean(a != 0 && b != 0),
                "||" => ZSharpConstantValue.FromBoolean(a != 0 || b != 0),
                "<" => ZSharpConstantValue.FromBoolean(a < b),
                "<=" => ZSharpConstantValue.FromBoolean(a <= b),
                ">" => ZSharpConstantValue.FromBoolean(a > b),
                ">=" => ZSharpConstantValue.FromBoolean(a >= b),
                "==" => ZSharpConstantValue.FromBoolean(a == b),
                "!=" => ZSharpConstantValue.FromBoolean(a != b),
                _ => IntegerOnly(op, span)
            };
        }
    }

    private ZSharpConstantValue? DivideByZero(ZSharpSpan span)
    {
        m_onError("Division by zero in a constant expression", span);
        return null;
    }

    private ZSharpConstantValue? IntegerOnly(string op, ZSharpSpan span)
    {
        m_onError($"Operator '{op}' requires integer operands", span);
        return null;
    }

    private ZSharpConstantValue? ParseUnary(int depth)
    {
        if (depth > MaxDepth)
        {
            m_onError("Constant expression is nested too deeply", m_reader.Current.Span);
            return null;
        }

        ZSharpToken token = m_reader.Current;
        if (token.Kind == ZSharpTokenKind.Symbol)
        {
            switch (token.Text)
            {
                case "-":
                    {
                        m_reader.Advance();
                        ZSharpConstantValue? operand = ParseUnary(depth + 1);
                        if (operand == null)
                            return null;

                        return operand.Kind == ZSharpConstantValue.ValueKind.Double
                            ? ZSharpConstantValue.FromDouble(-operand.Real)
                            : ZSharpConstantValue.FromInteger(-(int)operand.AsDouble());
                    }
                case "+":
                    m_reader.Advance();
                    return ParseUnary(depth + 1);
                case "!":
                    {
                        m_reader.Advance();
                        ZSharpConstantValue? operand = ParseUnary(depth + 1);
                        if (operand == null)
                            return null;

                        return ZSharpConstantValue.FromBoolean(operand.AsDouble() == 0);
                    }
                case "~":
                    {
                        m_reader.Advance();
                        ZSharpConstantValue? operand = ParseUnary(depth + 1);
                        if (operand == null)
                            return null;

                        return ZSharpConstantValue.FromInteger(~(int)operand.AsDouble());
                    }
            }
        }

        return ParsePrimary(depth);
    }

    private ZSharpConstantValue? ParsePrimary(int depth)
    {
        ZSharpToken token = m_reader.Current;
        switch (token.Kind)
        {
            case ZSharpTokenKind.Integer:
                m_reader.Advance();
                return ZSharpConstantValue.FromInteger(ParseIntegerText(token.Text, token.Span));
            case ZSharpTokenKind.Float:
                m_reader.Advance();
                return double.TryParse(token.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out double real)
                    ? ZSharpConstantValue.FromDouble(real)
                    : NonConstant(token);
            case ZSharpTokenKind.String:
                m_reader.Advance();
                return ZSharpConstantValue.FromString(token.Text);
            case ZSharpTokenKind.Identifier:
                return ParseIdentifier(token);
            case ZSharpTokenKind.Symbol when token.Text == "(":
                {
                    m_reader.Advance();
                    ZSharpConstantValue? inner = ParseBinary(0, depth + 1);
                    if (inner == null)
                        return null;

                    if (!m_reader.TryConsumeSymbol(")"))
                    {
                        m_onError("Expected ')'", token.Span);
                        return null;
                    }

                    return inner;
                }
        }

        return null;
    }

    private ZSharpConstantValue? ParseIdentifier(ZSharpToken token)
    {
        if (token.IsIdentifier("true"))
        {
            m_reader.Advance();
            return ZSharpConstantValue.FromBoolean(true);
        }

        if (token.IsIdentifier("false"))
        {
            m_reader.Advance();
            return ZSharpConstantValue.FromBoolean(false);
        }

        string name = token.Text;

        // Qualified enum member: MyEnum.Member
        if (m_reader.Peek(1).IsSymbol(".") && m_reader.Peek(2).Kind == ZSharpTokenKind.Identifier)
        {
            string qualified = $"{name}.{m_reader.Peek(2).Text}";
            ZSharpConstantValue? qualifiedValue = m_lookup(qualified);
            if (qualifiedValue != null)
            {
                m_reader.Advance();
                m_reader.Advance();
                m_reader.Advance();
                return qualifiedValue;
            }
        }

        ZSharpConstantValue? value = m_lookup(name);
        if (value == null)
            return null;

        m_reader.Advance();
        return value;
    }

    private ZSharpConstantValue? NonConstant(ZSharpToken token)
    {
        m_onError($"'{token.Text}' is not a constant expression", token.Span);
        return null;
    }

    private long ParseIntegerText(string text, ZSharpSpan span)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            if (long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hex))
                return unchecked((int)hex);
        }
        else if (long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number))
        {
            return unchecked((int)number);
        }

        m_onError($"Invalid integer literal '{text}'", span);
        return 0;
    }
}
