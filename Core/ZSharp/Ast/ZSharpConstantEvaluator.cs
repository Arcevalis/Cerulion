using System;
using System.Globalization;

namespace Cerulion.ZSharp.Ast;

/// <summary>
/// Folds an expression tree into a constant value. This is the single owner of
/// constant semantics: <c>const</c>, <c>enum</c> and <c>default</c> block values
/// all go through it, so precedence and operator behaviour cannot drift between
/// them.
/// </summary>
/// <remarks>
/// <see cref="TryEvaluate"/> returns false without an error when the expression
/// is simply not constant (a runtime identifier, a call, an assignment). That is
/// what lets a <c>default</c> block fall back to treating a bare identifier as
/// literal text, which is how properties such as <c>RenderStyle Add</c> work.
/// </remarks>
public sealed class ZSharpConstantEvaluator(Func<string, ZSharpConstantValue?> lookup)
{
    private readonly Func<string, ZSharpConstantValue?> m_lookup = lookup;

    public bool TryEvaluate(ZSharpExpression expression, out ZSharpConstantValue? value, out string? error)
    {
        error = null;
        value = Evaluate(expression, ref error);
        return value != null;
    }

    private ZSharpConstantValue? Evaluate(ZSharpExpression expression, ref string? error)
    {
        switch (expression)
        {
            case ZSharpLiteralExpression literal:
                return FromLiteral(literal, ref error);
            case ZSharpNameExpression name:
                return m_lookup(name.Name);
            case ZSharpSelfExpression:
                return null;
            case ZSharpSuperExpression:
                return null;
            case ZSharpMemberExpression member:
                return EvaluateMember(member);
            case ZSharpCallExpression:
                return null;
            case ZSharpIndexExpression:
                return null;
            case ZSharpUnaryExpression unary:
                return EvaluateUnary(unary, ref error);
            case ZSharpBinaryExpression binary:
                return EvaluateBinary(binary, ref error);
            case ZSharpConditionalExpression conditional:
                return EvaluateConditional(conditional, ref error);
            case ZSharpAssignmentExpression:
                return null;
            case ZSharpCastExpression cast:
                return EvaluateCast(cast, ref error);
        }

        return null;
    }

    private static ZSharpConstantValue? FromLiteral(ZSharpLiteralExpression literal, ref string? error)
    {
        switch (literal.Kind)
        {
            case ZSharpLiteralExpression.LiteralKind.Integer:
                return ZSharpConstantValue.FromInteger(literal.Integer);
            case ZSharpLiteralExpression.LiteralKind.Float:
                return ZSharpConstantValue.FromDouble(literal.Real);
            case ZSharpLiteralExpression.LiteralKind.String:
                return ZSharpConstantValue.FromString(literal.Text);
            case ZSharpLiteralExpression.LiteralKind.Boolean:
                return ZSharpConstantValue.FromBoolean(literal.Boolean);
            case ZSharpLiteralExpression.LiteralKind.Null:
                // `null` is a constant, so it can be a parameter default: the reference
                // declares its optional object and struct arguments that way.
                return ZSharpConstantValue.FromNull();
            default:
                return null;
        }
    }

    private ZSharpConstantValue? EvaluateMember(ZSharpMemberExpression member)
    {
        // Qualified enum member: MyEnum.Member. Bare members are already in the
        // lookup table, so only the qualified spelling is tried here.
        if (member.Target is ZSharpNameExpression name)
            return m_lookup($"{name.Name}.{member.Member}");

        return null;
    }

    private ZSharpConstantValue? EvaluateUnary(ZSharpUnaryExpression unary, ref string? error)
    {
        if (unary.Postfix || unary.Operator is "++" or "--")
            return null;

        ZSharpConstantValue? operand = Evaluate(unary.Operand, ref error);
        if (operand == null)
            return null;

        switch (unary.Operator)
        {
            case "+":
                return operand;
            case "-":
                return operand.Kind == ZSharpConstantValue.ValueKind.Double
                    ? ZSharpConstantValue.FromDouble(-operand.Real)
                    : ZSharpConstantValue.FromInteger(-(int)operand.AsDouble());
            case "!":
                return ZSharpConstantValue.FromBoolean(operand.AsDouble() == 0);
            case "~":
                return ZSharpConstantValue.FromInteger(~(int)operand.AsDouble());
        }

        error = $"Unsupported unary operator '{unary.Operator}' in a constant expression";
        return null;
    }

    private ZSharpConstantValue? EvaluateBinary(ZSharpBinaryExpression binary, ref string? error)
    {
        ZSharpConstantValue? left = Evaluate(binary.Left, ref error);
        if (left == null)
            return null;

        // Short circuit, matching the evaluator that ran before expressions were
        // parsed into a tree: the right side of && and || is only folded when it
        // is reachable, so "false && (1/0)" stays constant.
        if (binary.Operator == "&&" && left.AsDouble() == 0)
            return ZSharpConstantValue.FromBoolean(false);

        if (binary.Operator == "||" && left.AsDouble() != 0)
            return ZSharpConstantValue.FromBoolean(true);

        ZSharpConstantValue? right = Evaluate(binary.Right, ref error);
        if (right == null)
            return null;

        if (binary.Operator == "..")
            return ZSharpConstantValue.FromString(left.ToString() + right.ToString());

        if (binary.Operator == "+" &&
            (left.Kind == ZSharpConstantValue.ValueKind.String || right.Kind == ZSharpConstantValue.ValueKind.String))
        {
            return ZSharpConstantValue.FromString(left.ToString() + right.ToString());
        }

        if (!left.IsNumeric || !right.IsNumeric)
        {
            error = $"Operator '{binary.Operator}' cannot be applied to non numeric values";
            return null;
        }

        bool useDouble = left.Kind == ZSharpConstantValue.ValueKind.Double ||
            right.Kind == ZSharpConstantValue.ValueKind.Double;

        if (useDouble)
        {
            double a = left.AsDouble();
            double b = right.AsDouble();
            switch (binary.Operator)
            {
                case "+":
                    return ZSharpConstantValue.FromDouble(a + b);
                case "-":
                    return ZSharpConstantValue.FromDouble(a - b);
                case "*":
                    return ZSharpConstantValue.FromDouble(a * b);
                case "/":
                    return b == 0 ? DivideByZero(ref error) : ZSharpConstantValue.FromDouble(a / b);
                case "%":
                    return b == 0 ? DivideByZero(ref error) : ZSharpConstantValue.FromDouble(a % b);
                case "<":
                    return ZSharpConstantValue.FromBoolean(a < b);
                case "<=":
                    return ZSharpConstantValue.FromBoolean(a <= b);
                case ">":
                    return ZSharpConstantValue.FromBoolean(a > b);
                case ">=":
                    return ZSharpConstantValue.FromBoolean(a >= b);
                case "==":
                    return ZSharpConstantValue.FromBoolean(a == b);
                case "!=":
                    return ZSharpConstantValue.FromBoolean(a != b);
                default:
                    error = $"Operator '{binary.Operator}' requires integer operands";
                    return null;
            }
        }

        unchecked
        {
            int a = (int)left.AsDouble();
            int b = (int)right.AsDouble();
            switch (binary.Operator)
            {
                case "+":
                    return ZSharpConstantValue.FromInteger(a + b);
                case "-":
                    return ZSharpConstantValue.FromInteger(a - b);
                case "*":
                    return ZSharpConstantValue.FromInteger(a * b);
                case "/":
                    return b == 0 ? DivideByZero(ref error) : ZSharpConstantValue.FromInteger(a / b);
                case "%":
                    return b == 0 ? DivideByZero(ref error) : ZSharpConstantValue.FromInteger(a % b);
                case "<<":
                    return ZSharpConstantValue.FromInteger(a << (b & 31));
                case ">>":
                    return ZSharpConstantValue.FromInteger(a >> (b & 31));
                case "&":
                    return ZSharpConstantValue.FromInteger(a & b);
                case "|":
                    return ZSharpConstantValue.FromInteger(a | b);
                case "^":
                    return ZSharpConstantValue.FromInteger(a ^ b);
                case "&&":
                    return ZSharpConstantValue.FromBoolean(a != 0 && b != 0);
                case "||":
                    return ZSharpConstantValue.FromBoolean(a != 0 || b != 0);
                case "<":
                    return ZSharpConstantValue.FromBoolean(a < b);
                case "<=":
                    return ZSharpConstantValue.FromBoolean(a <= b);
                case ">":
                    return ZSharpConstantValue.FromBoolean(a > b);
                case ">=":
                    return ZSharpConstantValue.FromBoolean(a >= b);
                case "==":
                    return ZSharpConstantValue.FromBoolean(a == b);
                case "!=":
                    return ZSharpConstantValue.FromBoolean(a != b);
                default:
                    error = $"Operator '{binary.Operator}' requires integer operands";
                    return null;
            }
        }
    }

    private ZSharpConstantValue? EvaluateConditional(ZSharpConditionalExpression conditional, ref string? error)
    {
        ZSharpConstantValue? condition = Evaluate(conditional.Condition, ref error);
        if (condition == null)
            return null;

        return Evaluate(condition.AsDouble() != 0 ? conditional.WhenTrue : conditional.WhenFalse, ref error);
    }

    private ZSharpConstantValue? EvaluateCast(ZSharpCastExpression cast, ref string? error)
    {
        ZSharpConstantValue? operand = Evaluate(cast.Operand, ref error);
        if (operand == null || !operand.IsNumeric)
            return null;

        switch (cast.Type.Name.ToLowerInvariant())
        {
            case "int":
                return ZSharpConstantValue.FromInteger(unchecked((int)operand.AsDouble()));
            case "uint":
                return ZSharpConstantValue.FromInteger(unchecked((uint)operand.AsDouble()));
            case "float":
            case "double":
                return ZSharpConstantValue.FromDouble(operand.AsDouble());
            case "bool":
                return ZSharpConstantValue.FromBoolean(operand.AsDouble() != 0);
        }

        return null;
    }

    private static ZSharpConstantValue? DivideByZero(ref string? error)
    {
        error = "Division by zero in a constant expression";
        return null;
    }

    /// <summary>
    /// Parses the text of an integer literal, including the hexadecimal form and
    /// the wrapping to 32 bits that the language uses.
    /// </summary>
    public static long ParseIntegerLiteral(string text)
    {
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            return long.TryParse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out long hex)
                ? unchecked((int)hex)
                : 0;
        }

        return long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out long number)
            ? unchecked((int)number)
            : 0;
    }
}
