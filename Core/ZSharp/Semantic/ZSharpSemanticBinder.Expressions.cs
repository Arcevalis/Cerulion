using System.Collections.Generic;
using Cerulion.ZSharp.Ast;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// Expression binding: name resolution, type checking and conversion insertion.
/// </summary>
public sealed partial class ZSharpSemanticBinder
{
    private ZSharpBoundExpression BindExpression(ZSharpExpression expression, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        switch (expression)
        {
            case ZSharpLiteralExpression literal:
                return BindLiteral(literal);
            case ZSharpSelfExpression self:
                if (inStatic)
                {
                    SemanticError("'self' cannot be used in a static function", self.Span);
                    return ErrorExpression(self.Span);
                }

                return new ZSharpBoundSelf(selfClass.Type, self.Span);
            case ZSharpSuperExpression super:
                SemanticError("'super' can only be used to call an inherited function", super.Span);
                return ErrorExpression(super.Span);
            case ZSharpNameExpression name:
                return BindName(name, scope, selfClass, inStatic);
            case ZSharpMemberExpression member:
                return BindMember(member, scope, selfClass, inStatic);
            case ZSharpCallExpression call:
                return BindCall(call, scope, selfClass, inStatic);
            case ZSharpIndexExpression index:
                SemanticError("Arrays are not supported yet", index.Span);
                return ErrorExpression(index.Span);
            case ZSharpUnaryExpression unary:
                return BindUnary(unary, scope, selfClass, inStatic);
            case ZSharpBinaryExpression binary:
                return BindBinary(binary, scope, selfClass, inStatic);
            case ZSharpConditionalExpression conditional:
                return BindConditional(conditional, scope, selfClass, inStatic);
            case ZSharpAssignmentExpression assignment:
                return BindAssignment(assignment, scope, selfClass, inStatic);
            case ZSharpCastExpression cast:
                return BindCast(cast, scope, selfClass, inStatic);
        }

        SemanticError("Unsupported expression", expression.Span);
        return ErrorExpression(expression.Span);
    }

    private static ZSharpBoundLiteral BindLiteral(ZSharpLiteralExpression literal) => literal.Kind switch
    {
        ZSharpLiteralExpression.LiteralKind.Integer => ZSharpBoundLiteral.FromInteger(literal.Integer, literal.Span),
        ZSharpLiteralExpression.LiteralKind.Float => ZSharpBoundLiteral.FromDouble(literal.Real, literal.Span),
        ZSharpLiteralExpression.LiteralKind.String => ZSharpBoundLiteral.FromString(literal.Text, literal.Span),
        ZSharpLiteralExpression.LiteralKind.Boolean => ZSharpBoundLiteral.FromBoolean(literal.Boolean, literal.Span),
        _ => ZSharpBoundLiteral.FromNull(literal.Span)
    };

    private ZSharpBoundExpression BindName(ZSharpNameExpression name, ZSharpScope scope, ZSharpClassInfo selfClass,
        bool inStatic)
    {
        if (scope.TryLookup(name.Name, out ZSharpLocalInfo? local) && local != null)
            return new ZSharpBoundLocal(local, name.Span);

        if (m_script.ConstantLookup.TryGetValue(name.Name, out ZSharpConstantValue? constant) && constant != null)
            return LiteralFromConstant(constant, name.Span);

        ZSharpFieldInfo? field = selfClass.FindField(name.Name);
        if (field != null)
            return BindFieldAccess(field, null, selfClass, inStatic, name.Span);

        ZSharpMethodInfo? method = selfClass.FindMethod(name.Name);
        if (method != null)
        {
            SemanticError($"Function '{name.Name}' must be called", name.Span);
            return ErrorExpression(name.Span);
        }

        if (m_classes.ContainsKey(name.Name) || ZSharpNativeClasses.IsNativeClassName(name.Name))
        {
            SemanticError($"'{name.Name}' is a type and cannot be used as a value", name.Span);
            return ErrorExpression(name.Span);
        }

        SemanticError($"Unknown name '{name.Name}'", name.Span);
        return ErrorExpression(name.Span);
    }

    private ZSharpBoundExpression BindFieldAccess(ZSharpFieldInfo field, ZSharpBoundExpression? target,
        ZSharpClassInfo selfClass, bool inStatic, ZSharpSpan span)
    {
        if (!CanAccess(field, selfClass))
        {
            SemanticError($"'{field.Name}' is not accessible from class '{selfClass.Name}'", span);
            return ErrorExpression(span);
        }

        if (field.IsStatic)
            return new ZSharpBoundFieldAccess(field, null, span);

        if (inStatic)
        {
            SemanticError($"Instance field '{field.Name}' cannot be used in a static function", span);
            return ErrorExpression(span);
        }

        // M1 gives each entity one behavior instance and generates script fields
        // as its instance fields, so a script field reached through another object
        // would quietly read or write this entity's field. Native fields are fine:
        // they go through the entity handle.
        if (!field.DeclaringClass.IsNative && target is not (null or ZSharpBoundSelf))
        {
            SemanticError(
                $"Reading or writing the script field '{field.Name}' through another object is not supported", span);
            return ErrorExpression(span);
        }

        return new ZSharpBoundFieldAccess(field, target ?? new ZSharpBoundSelf(selfClass.Type, span), span);
    }

    private ZSharpBoundExpression BindMember(ZSharpMemberExpression member, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        // A qualified enum member is a constant, not an object access.
        if (member.Target is ZSharpNameExpression targetName &&
            m_script.ConstantLookup.TryGetValue($"{targetName.Name}.{member.Member}", out ZSharpConstantValue? enumValue) &&
            enumValue != null)
        {
            return LiteralFromConstant(enumValue, member.Span);
        }

        ZSharpBoundExpression target = BindExpression(member.Target, scope, selfClass, inStatic);
        if (target.Type.IsError)
            return target;

        if (target.Type.Kind == ZSharpTypeKind.Vector3)
            return BindVectorMember(target, member.Member, member.Span);

        if (!target.Type.IsClass)
        {
            SemanticError($"'{member.Member}' cannot be read because the value is not an object", member.Span);
            return ErrorExpression(member.Span);
        }

        ZSharpFieldInfo? field = target.Type.Class!.FindField(member.Member);
        if (field != null)
            return BindFieldAccess(field, target, selfClass, inStatic, member.Span);

        if (target.Type.Class!.FindMethod(member.Member) != null)
        {
            SemanticError($"Function '{member.Member}' must be called", member.Span);
            return ErrorExpression(member.Span);
        }

        SemanticError($"Class '{target.Type.Class!.Name}' has no member '{member.Member}'", member.Span);
        return ErrorExpression(member.Span);
    }

    /// <summary>
    /// A read only member of a vector. A component cannot be assigned to, because
    /// the vector is a value type and the write would be lost.
    /// </summary>
    private ZSharpBoundExpression BindVectorMember(ZSharpBoundExpression target, string member, ZSharpSpan span)
    {
        ZSharpTypeInfo? type = member switch
        {
            "X" or "Y" or "Z" or "Length" or "LengthSquared" => ZSharpTypeInfo.Double,
            _ => null
        };

        if (type == null)
        {
            SemanticError($"Vector3 has no member '{member}'", span);
            return ErrorExpression(span);
        }

        return new ZSharpBoundVectorMember(target, member, type, span);
    }

    private ZSharpBoundExpression BindCall(ZSharpCallExpression call, ZSharpScope scope, ZSharpClassInfo selfClass,
        bool inStatic)
    {
        switch (call.Target)
        {
            case ZSharpSuperExpression:
                SemanticError("'super' must be followed by a function name", call.Span);
                return ErrorExpression(call.Span);
            case ZSharpMemberExpression member when member.Target is ZSharpSuperExpression:
                return BindSuperCall(member, call, scope, selfClass, inStatic);
            case ZSharpMemberExpression member:
                return BindMemberCall(member, call, scope, selfClass, inStatic);
            case ZSharpNameExpression name:
                return BindNamedCall(name, call, scope, selfClass, inStatic);
        }

        SemanticError("This expression cannot be called", call.Span);
        return ErrorExpression(call.Span);
    }

    private ZSharpBoundExpression BindSuperCall(ZSharpMemberExpression member, ZSharpCallExpression call,
        ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpMethodInfo? method = selfClass.BaseClass?.FindMethod(member.Member);
        if (method == null)
        {
            SemanticError($"No inherited function '{member.Member}' to call", member.Span);
            return ErrorExpression(call.Span);
        }

        if (inStatic)
        {
            SemanticError("'super' cannot be used in a static function", member.Span);
            return ErrorExpression(call.Span);
        }

        if (!CanAccess(method, selfClass))
        {
            SemanticError($"'{member.Member}' is not accessible from class '{selfClass.Name}'", member.Span);
            return ErrorExpression(call.Span);
        }

        List<ZSharpBoundExpression>? arguments = BindArguments(method, call.Arguments, scope, selfClass, inStatic);
        if (arguments == null)
            return ErrorExpression(call.Span);

        return new ZSharpBoundMethodCall(method, null, arguments, isSuperCall: true, call.Span);
    }

    private ZSharpBoundExpression BindMemberCall(ZSharpMemberExpression member, ZSharpCallExpression call,
        ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpBoundExpression target = BindExpression(member.Target, scope, selfClass, inStatic);
        if (target.Type.IsError)
            return target;

        if (!target.Type.IsClass)
        {
            SemanticError($"'{member.Member}' cannot be called because the value is not an object", member.Span);
            return ErrorExpression(call.Span);
        }

        ZSharpMethodInfo? method = target.Type.Class!.FindMethod(member.Member);
        if (method == null)
        {
            SemanticError($"Class '{target.Type.Class!.Name}' has no function '{member.Member}'", member.Span);
            return ErrorExpression(call.Span);
        }

        if (!CanAccess(method, selfClass))
        {
            SemanticError($"'{member.Member}' is not accessible from class '{selfClass.Name}'", member.Span);
            return ErrorExpression(call.Span);
        }

        // M1 calls the behavior's own instance function. Calling a script function
        // on another object would silently run it against this entity instead.
        if (!method.IsStatic && !method.DeclaringClass.IsNative && target is not ZSharpBoundSelf)
        {
            SemanticError(
                $"Calling the script function '{member.Member}' on another object is not supported", member.Span);
            return ErrorExpression(call.Span);
        }

        List<ZSharpBoundExpression>? arguments = BindArguments(method, call.Arguments, scope, selfClass, inStatic);
        if (arguments == null)
            return ErrorExpression(call.Span);

        // A static function called through an instance must not emit the target,
        // because C# rejects it.
        return new ZSharpBoundMethodCall(method, method.IsStatic ? null : target, arguments, isSuperCall: false,
            call.Span);
    }

    private ZSharpBoundExpression BindNamedCall(ZSharpNameExpression name, ZSharpCallExpression call,
        ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        // A class name in call position is a cast: RadiusDebug(cube).
        if (m_classes.TryGetValue(name.Name, out ZSharpClassInfo? castClass))
            return BindClassCallCast(castClass.Type, name, call, scope, selfClass, inStatic);

        if (ZSharpNativeClasses.IsNativeClassName(name.Name))
            return BindClassCallCast(ZSharpNativeClasses.Resolve(name.Name)!, name, call, scope, selfClass, inStatic);

        // A primitive type in call position is a numeric cast: double(Radius).
        ZSharpTypeInfo? primitive = ZSharpNativeClasses.Resolve(name.Name);
        if (primitive != null)
        {
            if (call.Arguments.Count != 1)
            {
                SemanticError($"'{name.Name}(...)' takes exactly one value", call.Span);
                return ErrorExpression(call.Span);
            }

            ZSharpBoundExpression operand = BindExpression(call.Arguments[0], scope, selfClass, inStatic);
            if (operand.Type.IsError)
                return operand;

            return MakeCast(operand, primitive, call.Span);
        }

        ZSharpMethodInfo? method = selfClass.FindMethod(name.Name);
        if (method == null)
        {
            SemanticError($"Unknown function '{name.Name}'", name.Span);
            return ErrorExpression(call.Span);
        }

        // A static function has no instance, so calling an instance function from
        // one would generate a call on a self that does not exist.
        if (!method.IsStatic && inStatic)
        {
            SemanticError($"Instance function '{name.Name}' cannot be called in a static function", name.Span);
            return ErrorExpression(call.Span);
        }

        if (!CanAccess(method, selfClass))
        {
            SemanticError($"'{name.Name}' is not accessible from class '{selfClass.Name}'", name.Span);
            return ErrorExpression(call.Span);
        }

        List<ZSharpBoundExpression>? arguments = BindArguments(method, call.Arguments, scope, selfClass, inStatic);
        if (arguments == null)
            return ErrorExpression(call.Span);

        ZSharpBoundExpression? target = method.IsStatic ? null : new ZSharpBoundSelf(selfClass.Type, name.Span);
        return new ZSharpBoundMethodCall(method, target, arguments, isSuperCall: false, call.Span);
    }

    private ZSharpBoundExpression BindClassCallCast(ZSharpTypeInfo castType, ZSharpNameExpression name,
        ZSharpCallExpression call, ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        if (call.Arguments.Count != 1)
        {
            SemanticError($"A cast to '{castType.DisplayName}' takes exactly one value", call.Span);
            return ErrorExpression(call.Span);
        }

        ZSharpBoundExpression operand = BindExpression(call.Arguments[0], scope, selfClass, inStatic);
        if (operand.Type.IsError)
            return operand;

        if (!operand.Type.IsClass && !operand.Type.IsNull)
        {
            SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{castType.DisplayName}'", call.Span);
            return ErrorExpression(call.Span);
        }

        return new ZSharpBoundCast(operand, castType, call.Span);
    }

    private List<ZSharpBoundExpression>? BindArguments(ZSharpMethodInfo method,
        List<ZSharpExpression> arguments, ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        if (arguments.Count != method.Parameters.Count)
        {
            SemanticError(
                $"Function '{method.Name}' expects {method.Parameters.Count} argument(s) but was given {arguments.Count}",
                SpanOf(arguments, method));
            return null;
        }

        List<ZSharpBoundExpression> bound = [];
        for (int i = 0; i < arguments.Count; i++)
        {
            ZSharpBoundExpression argument = BindExpression(arguments[i], scope, selfClass, inStatic);

            ZSharpParameterInfo parameter = method.Parameters[i];
            if (!argument.Type.IsError && !ZSharpConversions.CanImplicitlyConvert(argument.Type, parameter.Type))
            {
                SemanticError(
                    $"Argument {i + 1} of '{method.Name}' is '{parameter.Type.DisplayName}' but got '{argument.Type.DisplayName}'",
                    arguments[i].Span);
            }
            else
            {
                argument = Coerce(argument, parameter.Type, arguments[i].Span);
            }

            bound.Add(argument);
        }

        return bound;
    }

    private static ZSharpSpan SpanOf(List<ZSharpExpression> arguments, ZSharpMethodInfo method) =>
        arguments.Count > 0 ? arguments[0].Span : method.Span;

    private ZSharpBoundExpression BindUnary(ZSharpUnaryExpression unary, ZSharpScope scope, ZSharpClassInfo selfClass,
        bool inStatic)
    {
        if (unary.Operator == "!")
            return new ZSharpBoundUnary("!", BindCondition(unary.Operand, scope, selfClass, inStatic), unary.Postfix,
                ZSharpTypeInfo.Bool, unary.Span);

        ZSharpBoundExpression operand = BindExpression(unary.Operand, scope, selfClass, inStatic);
        if (operand.Type.IsError)
            return operand;

        if (unary.Operator is "++" or "--")
        {
            ZSharpBoundExpression? target = BindAssignable(operand, unary.Span);
            if (target == null)
                return ErrorExpression(unary.Span);

            if (!target.Type.IsNumeric)
            {
                SemanticError($"'{unary.Operator}' requires a number", unary.Span);
                return ErrorExpression(unary.Span);
            }

            return new ZSharpBoundUnary(unary.Operator, target, unary.Postfix, target.Type, unary.Span);
        }

        if (!operand.Type.IsNumeric)
        {
            SemanticError($"Operator '{unary.Operator}' requires a number, not '{operand.Type.DisplayName}'", unary.Span);
            return ErrorExpression(unary.Span);
        }

        if (unary.Operator == "~" && !operand.Type.IsIntegral)
        {
            SemanticError("Operator '~' requires an integer", unary.Span);
            return ErrorExpression(unary.Span);
        }

        if (unary.Operator == "-" && operand.Type.Kind == ZSharpTypeKind.Uint)
        {
            SemanticError("Cannot negate an unsigned value without a cast", unary.Span);
            return ErrorExpression(unary.Span);
        }

        return new ZSharpBoundUnary(unary.Operator, operand, unary.Postfix, operand.Type, unary.Span);
    }

    private ZSharpBoundExpression BindBinary(ZSharpBinaryExpression binary, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        if (binary.Operator is "&&" or "||")
        {
            ZSharpBoundExpression left = BindCondition(binary.Left, scope, selfClass, inStatic);
            ZSharpBoundExpression right = BindCondition(binary.Right, scope, selfClass, inStatic);
            return new ZSharpBoundBinary(binary.Operator, left, right, ZSharpTypeInfo.Bool, ZSharpTypeInfo.Bool,
                binary.Span);
        }

        ZSharpBoundExpression leftOperand = BindExpression(binary.Left, scope, selfClass, inStatic);
        ZSharpBoundExpression rightOperand = BindExpression(binary.Right, scope, selfClass, inStatic);
        if (leftOperand.Type.IsError || rightOperand.Type.IsError)
            return ErrorExpression(binary.Span);

        if (binary.Operator is "==" or "!=")
            return BindEquality(binary, leftOperand, rightOperand);

        if (binary.Operator is "<" or "<=" or ">" or ">=")
        {
            if (!leftOperand.Type.IsNumeric || !rightOperand.Type.IsNumeric)
            {
                SemanticError($"Operator '{binary.Operator}' requires two numbers", binary.Span);
                return ErrorExpression(binary.Span);
            }

            return new ZSharpBoundBinary(binary.Operator, leftOperand, rightOperand,
                ZSharpConversions.Promote(leftOperand.Type, rightOperand.Type), ZSharpTypeInfo.Bool, binary.Span);
        }

        if (binary.Operator == "..")
        {
            ZSharpTypeInfo? concatType = ZSharpConversions.ResolveBinaryOperandType("..", leftOperand.Type,
                rightOperand.Type);
            if (concatType == null)
            {
                SemanticError($"Operator '..' cannot concatenate '{leftOperand.Type.DisplayName}' and '{rightOperand.Type.DisplayName}'",
                    binary.Span);
                return ErrorExpression(binary.Span);
            }

            return new ZSharpBoundBinary("..", leftOperand, rightOperand, concatType, ZSharpTypeInfo.String, binary.Span);
        }

        // "+" also concatenates when either side is textual, matching how
        // constant folding has always treated it.
        if (binary.Operator == "+" &&
            (leftOperand.Type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name ||
             rightOperand.Type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name))
        {
            return new ZSharpBoundBinary("+", leftOperand, rightOperand, ZSharpTypeInfo.String, ZSharpTypeInfo.String,
                binary.Span);
        }

        ZSharpTypeInfo? operandType = ZSharpConversions.ResolveBinaryOperandType(binary.Operator, leftOperand.Type,
            rightOperand.Type);
        if (operandType == null)
        {
            SemanticError(
                $"Operator '{binary.Operator}' cannot be applied to '{leftOperand.Type.DisplayName}' and '{rightOperand.Type.DisplayName}'",
                binary.Span);
            return ErrorExpression(binary.Span);
        }

        ZSharpTypeInfo resultType = binary.Operator is "<<" or ">>" or "&" or "|" or "^"
            ? operandType
            : operandType;

        return new ZSharpBoundBinary(binary.Operator, leftOperand, rightOperand, operandType, resultType, binary.Span);
    }

    private ZSharpBoundExpression BindEquality(ZSharpBinaryExpression binary, ZSharpBoundExpression left,
        ZSharpBoundExpression right)
    {
        if (left.Type.IsNull || right.Type.IsNull)
        {
            ZSharpTypeInfo other = left.Type.IsNull ? right.Type : left.Type;
            if (!other.IsClass && !other.IsNull)
            {
                SemanticError($"Cannot compare '{other.DisplayName}' with null", binary.Span);
                return ErrorExpression(binary.Span);
            }

            return new ZSharpBoundBinary(binary.Operator, left, right, other.IsNull ? ZSharpTypeInfo.Null : other,
                ZSharpTypeInfo.Bool, binary.Span);
        }

        if (left.Type.IsClass || right.Type.IsClass)
        {
            if (!left.Type.IsClass || !right.Type.IsClass ||
                !(ZSharpConversions.IsAssignableToClass(left.Type.Class!, right.Type.Class!) ||
                  ZSharpConversions.IsAssignableToClass(right.Type.Class!, left.Type.Class!)))
            {
                SemanticError(
                    $"Cannot compare '{left.Type.DisplayName}' with '{right.Type.DisplayName}'", binary.Span);
                return ErrorExpression(binary.Span);
            }

            return new ZSharpBoundBinary(binary.Operator, left, right, left.Type, ZSharpTypeInfo.Bool, binary.Span);
        }

        if (left.Type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name ||
            right.Type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name)
        {
            bool leftIsText = left.Type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name;
            bool rightIsText = right.Type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name;
            if (!leftIsText || !rightIsText)
            {
                SemanticError(
                    $"Cannot compare '{left.Type.DisplayName}' with '{right.Type.DisplayName}'", binary.Span);
                return ErrorExpression(binary.Span);
            }

            // A string literal is a name wherever a name is expected, so comparing
            // a name with a literal is a name comparison.
            ZSharpTypeInfo operandType = left.Type.Kind == ZSharpTypeKind.Name || right.Type.Kind == ZSharpTypeKind.Name
                ? ZSharpTypeInfo.Name
                : ZSharpTypeInfo.String;

            return new ZSharpBoundBinary(binary.Operator, left, right, operandType, ZSharpTypeInfo.Bool, binary.Span);
        }

        if (left.Type.Kind == ZSharpTypeKind.Bool || right.Type.Kind == ZSharpTypeKind.Bool)
        {
            if (left.Type.Kind != right.Type.Kind)
            {
                SemanticError("Cannot compare a bool with a number", binary.Span);
                return ErrorExpression(binary.Span);
            }

            return new ZSharpBoundBinary(binary.Operator, left, right, ZSharpTypeInfo.Bool, ZSharpTypeInfo.Bool,
                binary.Span);
        }

        if (!left.Type.IsNumeric || !right.Type.IsNumeric)
        {
            SemanticError($"Cannot compare '{left.Type.DisplayName}' with '{right.Type.DisplayName}'", binary.Span);
            return ErrorExpression(binary.Span);
        }

        return new ZSharpBoundBinary(binary.Operator, left, right,
            ZSharpConversions.Promote(left.Type, right.Type), ZSharpTypeInfo.Bool, binary.Span);
    }

    private ZSharpBoundExpression BindConditional(ZSharpConditionalExpression conditional, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpBoundExpression condition = BindCondition(conditional.Condition, scope, selfClass, inStatic);
        ZSharpBoundExpression whenTrue = BindExpression(conditional.WhenTrue, scope, selfClass, inStatic);
        ZSharpBoundExpression whenFalse = BindExpression(conditional.WhenFalse, scope, selfClass, inStatic);

        if (whenTrue.Type.IsError || whenFalse.Type.IsError)
            return ErrorExpression(conditional.Span);

        ZSharpTypeInfo? common = CommonType(whenTrue.Type, whenFalse.Type);
        if (common == null)
        {
            SemanticError(
                $"The branches of a conditional must have a common type, not '{whenTrue.Type.DisplayName}' and '{whenFalse.Type.DisplayName}'",
                conditional.Span);
            return ErrorExpression(conditional.Span);
        }

        return new ZSharpBoundConditional(condition, Coerce(whenTrue, common, conditional.Span),
            Coerce(whenFalse, common, conditional.Span), common, conditional.Span);
    }

    private static ZSharpTypeInfo? CommonType(ZSharpTypeInfo left, ZSharpTypeInfo right)
    {
        if (left.Equals(right))
            return left;

        if (left.IsNull && right.IsClass)
            return right;

        if (right.IsNull && left.IsClass)
            return left;

        if (left.IsClass && right.IsClass)
        {
            if (ZSharpConversions.IsAssignableToClass(left.Class!, right.Class!))
                return right;

            if (ZSharpConversions.IsAssignableToClass(right.Class!, left.Class!))
                return left;

            return null;
        }

        if (left.IsNumeric && right.IsNumeric)
            return ZSharpConversions.Promote(left, right);

        return null;
    }

    private ZSharpBoundExpression BindAssignment(ZSharpAssignmentExpression assignment, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpBoundExpression boundTarget = BindExpression(assignment.Target, scope, selfClass, inStatic);
        ZSharpBoundExpression value = BindExpression(assignment.Value, scope, selfClass, inStatic);

        ZSharpBoundExpression? target = BindAssignable(boundTarget, assignment.Target.Span);
        if (target == null)
        {
            // The target already produced the diagnostic. Returning the value would
            // turn `x = 1;` into a bare `1;`, which the statement binder would then
            // report a second time.
            return ErrorExpression(assignment.Span);
        }

        if (value.Type.IsError)
            return ErrorExpression(assignment.Span);

        if (assignment.Operator == "=")
        {
            if (!ZSharpConversions.CanImplicitlyConvert(value.Type, target.Type))
            {
                SemanticError(
                    $"Cannot assign '{value.Type.DisplayName}' to '{target.Type.DisplayName}'", assignment.Span);
            }

            return new ZSharpBoundAssignment("=", target, Coerce(value, target.Type, assignment.Value.Span),
                assignment.Span);
        }

        string binaryOperator = assignment.Operator[..^1];

        if (binaryOperator == "+" && target.Type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name)
            return new ZSharpBoundAssignment(assignment.Operator, target, value, assignment.Span);

        if (!target.Type.IsNumeric)
        {
            SemanticError($"Operator '{assignment.Operator}' requires a number on the left", assignment.Span);
            return ErrorExpression(assignment.Span);
        }

        if (binaryOperator is "<<" or ">>" or "&" or "|" or "^")
        {
            if (!target.Type.IsIntegral || !value.Type.IsIntegral)
            {
                SemanticError($"Operator '{assignment.Operator}' requires integers", assignment.Span);
                return ErrorExpression(assignment.Span);
            }
        }
        else if (!value.Type.IsNumeric)
        {
            // A compound assignment is evaluated as `target = (T)(target op value)`
            // in both languages, so any numeric operand is fine and C# inserts the
            // narrowing conversion itself.
            SemanticError($"Operator '{assignment.Operator}' requires a number on the right", assignment.Span);
        }

        return new ZSharpBoundAssignment(assignment.Operator, target, value, assignment.Span);
    }

    /// <summary>
    /// Validates that an expression can be assigned to. Returns null after
    /// reporting, so callers stop before generating nonsense.
    /// </summary>
    private ZSharpBoundExpression? BindAssignable(ZSharpBoundExpression bound, ZSharpSpan span)
    {
        switch (bound)
        {
            case ZSharpBoundLocal:
                return bound;
            case ZSharpBoundFieldAccess fieldAccess:
                if (fieldAccess.Field.IsReadOnly)
                {
                    SemanticError($"Field '{fieldAccess.Field.Name}' is read only", span);
                    return null;
                }

                if (fieldAccess.Field.Type.IsError)
                    return null;

                return fieldAccess;
            case ZSharpBoundError:
                return null;
            default:
                SemanticError("Only a variable or a field can be assigned to", span);
                return null;
        }
    }

    private ZSharpBoundExpression BindCondition(ZSharpExpression expression, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpBoundExpression bound = BindExpression(expression, scope, selfClass, inStatic);
        return MakeCondition(bound, expression.Span);
    }

    private ZSharpBoundExpression MakeCondition(ZSharpBoundExpression bound, ZSharpSpan span)
    {
        if (bound.Type.IsError)
            return bound;

        if (bound.Type.Kind == ZSharpTypeKind.Bool)
            return bound;

        if (bound.Type.IsClass || bound.Type.IsNumeric || bound.Type.IsNull)
            return new ZSharpBoundTruthTest(bound, span);

        SemanticError($"A condition must be a bool, a number or an object, not '{bound.Type.DisplayName}'", span);
        return bound;
    }

    /// <summary>
    /// Inserts the conversion the generated code needs. Numeric widening becomes
    /// an explicit cast because C# would otherwise reject <c>float f = 1;</c> when
    /// the value comes from a call. Class conversions and <c>null</c> need
    /// nothing: every class type is the same CLR value type.
    /// </summary>
    private static ZSharpBoundExpression Coerce(ZSharpBoundExpression expression, ZSharpTypeInfo target,
        ZSharpSpan span)
    {
        if (expression.Type.IsError || target.IsError || expression.Type.Equals(target))
            return expression;

        if (!ZSharpConversions.CanImplicitlyConvert(expression.Type, target))
            return expression;

        return target.IsNumeric ? new ZSharpBoundCast(expression, target, span) : expression;
    }

    private ZSharpBoundExpression BindCast(ZSharpCastExpression cast, ZSharpScope scope, ZSharpClassInfo selfClass,
        bool inStatic)
    {
        ZSharpBoundExpression operand = BindExpression(cast.Operand, scope, selfClass, inStatic);
        if (operand.Type.IsError)
            return operand;

        ZSharpTypeInfo target = ResolveType(cast.Type);
        if (target.IsError)
            return ErrorExpression(cast.Span);

        return MakeCast(operand, target, cast.Span);
    }

    private ZSharpBoundExpression MakeCast(ZSharpBoundExpression operand, ZSharpTypeInfo target, ZSharpSpan span)
    {
        if (target.IsVoid)
        {
            SemanticError("Cannot cast to void", span);
            return ErrorExpression(span);
        }

        if (operand.Type.Equals(target))
            return operand;

        if (target.IsClass)
        {
            if (operand.Type.IsClass || operand.Type.IsNull)
                return new ZSharpBoundCast(operand, target, span);

            SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{target.DisplayName}'", span);
            return ErrorExpression(span);
        }

        if (target.IsNumeric || target.Kind == ZSharpTypeKind.Bool)
        {
            if (operand.Type.IsNumeric || operand.Type.Kind == ZSharpTypeKind.Bool)
                return new ZSharpBoundCast(operand, target, span);

            SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{target.DisplayName}'", span);
            return ErrorExpression(span);
        }

        SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{target.DisplayName}'", span);
        return ErrorExpression(span);
    }
}
