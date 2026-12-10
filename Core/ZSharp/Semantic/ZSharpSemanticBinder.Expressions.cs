using System.Collections.Generic;
using Cerulion.Resources.Definitions.CVarInfo;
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

                if (selfClass.Kind != ZSharpClassKind.Actor)
                {
                    SemanticError(selfClass.Kind == ZSharpClassKind.StatusBar
                        ? "'self' has no meaning in a status bar class"
                        : "'self' has no meaning in an event handler class", self.Span);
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
                return BindIndex(index, scope, selfClass, inStatic);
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
            case ZSharpIsExpression isExpression:
                return BindIs(isExpression, scope, selfClass, inStatic);
            case ZSharpVectorExpression vector:
                return BindVectorLiteral(vector, scope, selfClass, inStatic);
        }

        SemanticError("Unsupported expression", expression.Span);
        return ErrorExpression(expression.Span);
    }

    private ZSharpBoundExpression BindVectorLiteral(ZSharpVectorExpression vector, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpTypeInfo type = vector.Elements.Count == 2 ? ZSharpTypeInfo.Vector2 : ZSharpTypeInfo.Vector3;
        List<ZSharpBoundExpression> elements = [];

        for (int i = 0; i < vector.Elements.Count; i++)
        {
            ZSharpBoundExpression element = BindExpression(vector.Elements[i], scope, selfClass, inStatic);
            if (element.Type.IsError)
                return element;

            if (!element.Type.IsNumeric)
            {
                SemanticError($"A vector component must be a number, not '{element.Type.DisplayName}'",
                    vector.Elements[i].Span);
                return ErrorExpression(vector.Span);
            }

            elements.Add(Coerce(element, ZSharpTypeInfo.Double, vector.Elements[i].Span));
        }

        return new ZSharpBoundVectorLiteral(type, elements, vector.Span);
    }

    private ZSharpBoundExpression BindIndex(ZSharpIndexExpression index, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpBoundExpression target = BindExpression(index.Target, scope, selfClass, inStatic);
        if (target.Type.IsError)
            return target;

        if (!target.Type.IsArray)
        {
            SemanticError($"'{target.Type.DisplayName}' cannot be indexed", index.Target.Span);
            return ErrorExpression(index.Span);
        }

        ZSharpBoundExpression boundIndex = BindExpression(index.Index, scope, selfClass, inStatic);
        if (boundIndex.Type.IsError)
            return boundIndex;

        if (boundIndex.Type.Kind is not (ZSharpTypeKind.Int or ZSharpTypeKind.Uint))
        {
            SemanticError($"An array index must be an integer, not '{boundIndex.Type.DisplayName}'", index.Index.Span);
            return ErrorExpression(index.Span);
        }

        return new ZSharpBoundIndex(target, boundIndex, index.Span);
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

        // ZScript spawn flags. Runtime spawns have no replacement pass, so the
        // value only has to be accepted and passed through.
        if (name.Name.Equals("NO_REPLACE", System.StringComparison.OrdinalIgnoreCase))
            return ZSharpBoundLiteral.FromInteger(1, name.Span);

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

        // A CVARINFO declaration makes the name a global the script can read and
        // write. A field of the same name above wins, which matches how ZDoom
        // resolves a member before a global.
        if (m_cvars != null && m_cvars.TryGetValue(name.Name, out CVarInfo? cvar))
            return new ZSharpBoundCVar(cvar.Name, CVarType(cvar.Type), name.Span);

        // The engine constants and globals come last, so everything a script
        // declares itself shadows them.
        ZSharpConstantValue? nativeConstant = ZSharpNativeConstants.Resolve(name.Name);
        if (nativeConstant != null)
            return LiteralFromConstant(nativeConstant, name.Span);

        if (ZSharpNativeGlobals.TryResolve(name.Name, out string property, out ZSharpTypeInfo globalType))
            return new ZSharpBoundGlobal(property, globalType, name.Span);

        SemanticError($"Unknown name '{name.Name}'", name.Span);
        return ErrorExpression(name.Span);
    }

    private static ZSharpTypeInfo CVarType(CVarValueType type) => type switch
    {
        CVarValueType.Int => ZSharpTypeInfo.Int,
        CVarValueType.Float => ZSharpTypeInfo.Double,
        CVarValueType.Bool => ZSharpTypeInfo.Bool,
        _ => ZSharpTypeInfo.String
    };

    private ZSharpBoundExpression BindFieldAccess(ZSharpFieldInfo field, ZSharpBoundExpression? target,
        ZSharpClassInfo selfClass, bool inStatic, ZSharpSpan span)
    {
        if (!CanAccess(field, selfClass))
        {
            SemanticError($"'{field.Name}' is not accessible from class '{selfClass.Name}'", span);
            return ErrorExpression(span);
        }

        // A script field lives on the class that declares it, so the reference
        // only works if that class compiles.
        RecordCrossClassReference(field.DeclaringClass, span);

        if (field.IsStatic)
            return new ZSharpBoundFieldAccess(field, null, span);

        // A bare field name means the implicit self, which a static function does
        // not have. An explicit object expression is fine, exactly as in ZScript:
        // a static helper can read a parameter's field.
        if (inStatic && target == null)
        {
            SemanticError($"Instance field '{field.Name}' cannot be used in a static function", span);
            return ErrorExpression(span);
        }

        // Every entity gets its own behavior instance, so a script field read or
        // written through another object resolves to that object's behavior at run
        // time. The generated code casts the target's behavior to the declaring
        // class, which is why the declaration's generated owner travels with it.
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

        // Font.CR_RED, TexMan.Type_MiscPatch and PSprite.WEAPON are constants that
        // belong to a native type, so they resolve without the host being a value.
        // A script class of the same name keeps its own members, and a local or a field
        // named Sector/Side shadows the type, so `sector.floor` on a local is an unknown
        // member rather than the plane constant.
        if (member.Target is ZSharpNameExpression nativeTarget &&
            !m_classes.ContainsKey(nativeTarget.Name) &&
            !scope.TryLookup(nativeTarget.Name, out _) &&
            selfClass.FindField(nativeTarget.Name) == null &&
            ZSharpNativeConstants.Resolve($"{nativeTarget.Name}.{member.Member}") is { } nativeValue)
        {
            return LiteralFromConstant(nativeValue, member.Span);
        }

        ZSharpBoundExpression target = BindExpression(member.Target, scope, selfClass, inStatic);
        if (target.Type.IsError)
            return target;

        if (target.Type.IsVector)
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
    /// the vector is a value type and the write would be lost. <c>Vector2</c> has
    /// no Z, because a script's 2D vector is a size, not a world coordinate.
    /// </summary>
    private ZSharpBoundExpression BindVectorMember(ZSharpBoundExpression target, string member, ZSharpSpan span)
    {
        bool isVector3 = target.Type.Kind == ZSharpTypeKind.Vector3;

        ZSharpTypeInfo? type = member switch
        {
            "X" or "Y" or "Length" or "LengthSquared" => ZSharpTypeInfo.Double,
            "Z" when isVector3 => ZSharpTypeInfo.Double,
            _ => null
        };

        if (type == null)
        {
            SemanticError($"{target.Type.DisplayName} has no member '{member}'", span);
            return ErrorExpression(span);
        }

        bool assignable = member is "X" or "Y" or "Z" &&
                          target is ZSharpBoundFieldAccess { Field.Native: ZSharpNativeField.Scale };
        return new ZSharpBoundVectorMember(target, member, type, span, assignable);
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
            case ZSharpIndexExpression index:
                return BindRngCall(index, call, scope, selfClass, inStatic);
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
        // A static function on a native host that is not a value: Screen, TexMan,
        // Console. The host name is not an expression, so this runs before the
        // target is bound. A script class of the same name keeps its own methods.
        if (member.Target is ZSharpNameExpression hostName &&
            !m_classes.ContainsKey(hostName.Name) &&
            ZSharpNativeStatics.FindStatic(hostName.Name, member.Member) is { } staticFunction)
        {
            return BindNativeCall(staticFunction, null, call, scope, selfClass, inStatic);
        }

        // A host that only carries statics is never a value, so a missing member is
        // reported as a missing function rather than as an unknown name.
        if (member.Target is ZSharpNameExpression staticHost &&
            !m_classes.ContainsKey(staticHost.Name) &&
            ZSharpNativeStatics.IsStaticHost(staticHost.Name))
        {
            SemanticError($"Class '{staticHost.Name}' has no function '{member.Member}'", member.Span);
            return ErrorExpression(call.Span);
        }

        // A static function called through a class name: RadiusDebug.Enable(mo)
        // or ThinkerIterator.Create("Actor"). A local or a field of the same name wins,
        // because the native class names are matched case insensitively: a local called
        // `sector` is a value, not the `Sector` type.
        if (member.Target is ZSharpNameExpression staticTarget &&
            !scope.TryLookup(staticTarget.Name, out _) &&
            selfClass.FindField(staticTarget.Name) == null)
        {
            ZSharpBoundExpression? staticCall =
                TryBindStaticCall(staticTarget.Name, member, call, scope, selfClass, inStatic);
            if (staticCall != null)
                return staticCall;
        }

        ZSharpBoundExpression target = BindExpression(member.Target, scope, selfClass, inStatic);
        if (target.Type.IsError)
            return target;

        // A method on a value type, such as Font.StringWidth. A value type has no
        // class to search, so it is looked up in the native table instead.
        if (ZSharpNativeStatics.FindInstance(target.Type, member.Member) is { } instanceFunction)
            return BindNativeCall(instanceFunction, target, call, scope, selfClass, inStatic);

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

        // An engine hook drives the entity that owns the behavior; running one on
        // another actor would silently tick the caller instead, so it is rejected
        // rather than lowered to something that does not mean what it says.
        if (IsEngineHook(method.Native) && member.Target is not ZSharpSelfExpression)
        {
            SemanticError($"The engine hook '{method.Name}' cannot be called on another object", member.Span);
            return ErrorExpression(call.Span);
        }

        // A script function lives on the class that declares it, so the reference
        // only works if that class compiles.
        RecordCrossClassReference(method.DeclaringClass, member.Span);

        // A script function reached through another object runs on that object's
        // behavior, which the generated code resolves from the target's entity.
        List<ZSharpBoundExpression>? arguments = BindArguments(method, call.Arguments, scope, selfClass, inStatic);
        if (arguments == null)
            return ErrorExpression(call.Span);

        // A static function called through an instance must not emit the target,
        // because C# rejects it.
        return new ZSharpBoundMethodCall(method, method.IsStatic ? null : target, arguments, isSuperCall: false,
            call.Span);
    }

    /// <summary>
    /// <c>Random[Loot](1, 6)</c>, the reference's stream syntax. The parser sees this
    /// as an index expression in call position, exactly as the reference grammar
    /// does, so the stream name is read from the index and never becomes a value.
    /// </summary>
    private ZSharpBoundExpression BindRngCall(ZSharpIndexExpression index, ZSharpCallExpression call,
        ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        if (index.Target is not ZSharpNameExpression name ||
            ZSharpNativeStatics.FindGlobal(name.Name) is not { TakesRngStream: true } function)
        {
            SemanticError("This expression cannot be called", call.Span);
            return ErrorExpression(call.Span);
        }

        string? stream = index.Index switch
        {
            ZSharpNameExpression streamName => streamName.Name,
            ZSharpLiteralExpression { Kind: ZSharpLiteralExpression.LiteralKind.String } literal => literal.Text,
            _ => null
        };

        if (string.IsNullOrEmpty(stream))
        {
            SemanticError($"'{name.Name}[...]' takes a stream name", index.Index.Span);
            return ErrorExpression(call.Span);
        }

        return BindNativeCall(function, null, call, scope, selfClass, inStatic, stream);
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
        // Vector2, Vector3 and Color are value types with a construction form, so
        // those are built rather than cast.
        ZSharpTypeInfo? primitive = ZSharpNativeClasses.Resolve(name.Name);
        if (primitive != null)
        {
            if (primitive.IsVector)
                return BindVectorConstruction(primitive, name, call, scope, selfClass, inStatic);

            if (primitive.Kind == ZSharpTypeKind.Color)
                return BindColorConstruction(name, call, scope, selfClass, inStatic);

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
            // A bare intrinsic such as Random(1, 6). Class members were searched
            // first, so a script function of the same name still wins, which is the
            // order the reference resolves in.
            if (ZSharpNativeStatics.FindGlobal(name.Name) is { } intrinsic)
                return BindNativeCall(intrinsic, null, call, scope, selfClass, inStatic);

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

        // The same rules as `as`: an upcast disappears, a downcast between unrelated
        // classes is the run time checked one.
        return MakeCast(operand, castType, call.Span);
    }

    private List<ZSharpBoundExpression>? BindArguments(ZSharpMethodInfo method,
        List<ZSharpExpression> arguments, ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        if (arguments.Count > method.Parameters.Count)
        {
            SemanticError(
                $"Function '{method.Name}' expects at most {method.Parameters.Count} argument(s) but was given {arguments.Count}",
                SpanOf(arguments, method));
            return null;
        }

        // Every parameter a call leaves out has to have a compile time default,
        // otherwise the call is simply short.
        for (int i = arguments.Count; i < method.Parameters.Count; i++)
        {
            if (method.Parameters[i].Default == null)
            {
                SemanticError(
                    $"Function '{method.Name}' expects {method.Parameters.Count} argument(s) but was given {arguments.Count}",
                    SpanOf(arguments, method));
                return null;
            }
        }

        List<ZSharpBoundExpression> bound = [];
        for (int i = 0; i < arguments.Count; i++)
        {
            ZSharpBoundExpression argument = BindExpression(arguments[i], scope, selfClass, inStatic);

            ZSharpParameterInfo parameter = method.Parameters[i];
            if (RejectNullForValueStruct(parameter, argument, $"Argument {i + 1} of '{method.Name}'",
                    arguments[i].Span))
            {
                bound.Add(argument);
                continue;
            }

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

        // Omitted arguments come from the declaration's default, which was
        // folded to a constant when the method was declared.
        for (int i = arguments.Count; i < method.Parameters.Count; i++)
        {
            ZSharpParameterInfo parameter = method.Parameters[i];
            ZSharpBoundExpression argument = LiteralFromConstant(parameter.Default!, parameter.Span);
            if (!ZSharpConversions.CanImplicitlyConvert(argument.Type, parameter.Type))
            {
                SemanticError(
                    $"The default value of parameter '{parameter.Name}' of '{method.Name}' is '{argument.Type.DisplayName}' but the parameter is '{parameter.Type.DisplayName}'",
                    parameter.Span);
            }
            else
            {
                argument = Coerce(argument, parameter.Type, parameter.Span);
            }

            bound.Add(argument);
        }

        return bound;
    }

    private static ZSharpSpan SpanOf(List<ZSharpExpression> arguments, ZSharpMethodInfo method) =>
        arguments.Count > 0 ? arguments[0].Span : method.Span;

    /// <summary>
    /// The natives that are engine hooks driven by the engine rather than actions a
    /// script may run on a handle. <c>IsDead</c> is a property read and excluded.
    /// </summary>
    private static bool IsEngineHook(ZSharpNativeMethod native) => native is
        ZSharpNativeMethod.Tick or ZSharpNativeMethod.PostBeginPlay or ZSharpNativeMethod.Initialize or
        ZSharpNativeMethod.DoEffect or ZSharpNativeMethod.OnDestroy or ZSharpNativeMethod.StatusBarInit or
        ZSharpNativeMethod.EventHandlerRenderUnderlay or ZSharpNativeMethod.EventHandlerRenderOverlay or
        ZSharpNativeMethod.StatusBarTick or ZSharpNativeMethod.StatusBarDraw or
        ZSharpNativeMethod.StatusBarScreenSizeChanged or ZSharpNativeMethod.StatusBarAttachToPlayer or
        ZSharpNativeMethod.StatusBarGetTop or ZSharpNativeMethod.StatusBarDrawCrosshair;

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

    /// <summary>Text that compares with <c>==</c>, including the string-backed aliases.</summary>
    private static bool IsTextish(ZSharpTypeInfo type) =>
        type.IsTextAlias || type.Kind is ZSharpTypeKind.String or ZSharpTypeKind.Name;

    /// <summary>
    /// <c>Color</c> is an <c>int</c> at run time, so it compares with another colour or
    /// with a number, the way the reference's packed <c>Color</c> does.
    /// </summary>
    private static bool IsColorComparable(ZSharpTypeInfo type) =>
        type.Kind == ZSharpTypeKind.Color || type.IsNumeric;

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

        if (left.Type.IsVector || right.Type.IsVector)
        {
            // Vectors compare component by component. A Vector2 and a Vector3 never
            // compare equal, so mixing them is an error rather than a silent false.
            if (left.Type.Kind != right.Type.Kind)
            {
                SemanticError($"Cannot compare '{left.Type.DisplayName}' with '{right.Type.DisplayName}'",
                    binary.Span);
                return ErrorExpression(binary.Span);
            }

            return new ZSharpBoundBinary(binary.Operator, left, right, left.Type, ZSharpTypeInfo.Bool, binary.Span);
        }

        // TextureID and Font are strings at run time and Color is an int, so they
        // compare the way those do. Without this a mod's `if (tex == "STBAR")` or
        // `if (col == 0)` is rejected even though the binder stores them as a string
        // and an int.
        bool leftIsText = IsTextish(left.Type);
        bool rightIsText = IsTextish(right.Type);

        if (leftIsText || rightIsText)
        {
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

        if (left.Type.Kind == ZSharpTypeKind.Color || right.Type.Kind == ZSharpTypeKind.Color)
        {
            if (!IsColorComparable(left.Type) || !IsColorComparable(right.Type))
            {
                SemanticError(
                    $"Cannot compare '{left.Type.DisplayName}' with '{right.Type.DisplayName}'", binary.Span);
                return ErrorExpression(binary.Span);
            }

            return new ZSharpBoundBinary(binary.Operator, left, right, ZSharpTypeInfo.Int, ZSharpTypeInfo.Bool,
                binary.Span);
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
            // A struct value always exists, so it has no null state to be set to: assigning
            // one would make the next field read fault instead of doing nothing.
            if (value.Type.IsNull && target.Type.IsClass && target.Type.Class is { IsValueStruct: true } valueStruct)
            {
                SemanticError($"'{valueStruct.Name}' is a value, so it cannot be set to null", assignment.Span);
                return ErrorExpression(assignment.Span);
            }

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
            case ZSharpBoundVectorMember { IsAssignable: true } vectorMember:
                return vectorMember;
            case ZSharpBoundIndex { Target: ZSharpBoundLocal } index:
                // An array is a reference type, so writing an element goes through
                // its indexer and never replaces the local itself.
                return index;
            case ZSharpBoundIndex { Target: ZSharpBoundFieldAccess field } index
                when field.Type.Element is { IsClass: false }:
                // A field can hold a live engine view (`Line.args`) whose element is a
                // value, which is writable. A view of objects (`Level.Sectors`, a
                // sector's lines) is engine owned and read only, and a script made array
                // cannot be a field at all, so this is the whole writable case.
                return index;
            case ZSharpBoundCVar:
                return bound;
            case ZSharpBoundError:
                return null;
            default:
                SemanticError("Only a variable, a field or an array element can be assigned to", span);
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

        // A whole number used where a real is expected becomes a real literal, so
        // the generated code reads `4.0d` instead of `((double)(4))`. The widening
        // is lossless for every value an int literal can hold.
        if (target.Kind == ZSharpTypeKind.Double && expression is ZSharpBoundLiteral literal &&
            !literal.IsFloatingPoint && !literal.IsString && !literal.IsBoolean && !literal.IsNull)
        {
            return ZSharpBoundLiteral.FromDouble(literal.Integer, span);
        }

        // `null` needs no conversion between the entity classes, which share one CLR
        // value type, but a wrapper class such as PSprite is a reference and its null
        // has to be emitted as `null`. The cast carries the target type to the backend.
        if (expression is ZSharpBoundLiteral { IsNull: true } && target.IsClass && target.Class?.ClrName != null)
            return new ZSharpBoundCast(expression, target, span);

        return target.IsNumeric ? new ZSharpBoundCast(expression, target, span) : expression;
    }

    private ZSharpBoundExpression? TryBindStaticCall(string typeName, ZSharpMemberExpression member,
        ZSharpCallExpression call, ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpClassInfo? classInfo = null;
        if (m_classes.TryGetValue(typeName, out ZSharpClassInfo? scriptClass))
            classInfo = scriptClass;
        else if (ZSharpNativeClasses.Resolve(typeName) is { IsClass: true } nativeType)
            classInfo = nativeType.Class;

        if (classInfo == null)
            return null;

        ZSharpMethodInfo? method = classInfo.FindMethod(member.Member);
        if (method == null)
        {
            SemanticError($"Class '{typeName}' has no function '{member.Member}'", member.Span);
            return ErrorExpression(call.Span);
        }

        if (!method.IsStatic)
        {
            SemanticError($"Function '{member.Member}' is not static; call it on an object", member.Span);
            return ErrorExpression(call.Span);
        }

        List<ZSharpBoundExpression>? arguments = BindArguments(method, call.Arguments, scope, selfClass, inStatic);
        if (arguments == null)
            return ErrorExpression(call.Span);

        // A static member of another script class is generated on that class, so
        // it is only reachable when the class compiles.
        RecordCrossClassReference(method.DeclaringClass, member.Span);

        return new ZSharpBoundMethodCall(method, null, arguments, isSuperCall: false, call.Span);
    }

    /// <summary>
    /// Binds a call to a native function. A <c>vararg</c> function takes its extra
    /// arguments as a flat boxed list, so each one is only checked for being
    /// boxable; the callee reads and validates them as its own tag list.
    /// </summary>
    private ZSharpBoundExpression BindNativeCall(ZSharpNativeFunctionInfo function, ZSharpBoundExpression? receiver,
        ZSharpCallExpression call, ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic,
        string? rngName = null)
    {
        string name = function.Host.Length == 0 ? function.Member : $"{function.Host}.{function.Member}";
        int fixedCount = function.Parameters.Count;
        int given = call.Arguments.Count;

        if (function.IsVarArg)
        {
            // A vararg call's trailing slots are the untyped list, so its fixed
            // arguments are all required: a default and a tag list would be
            // indistinguishable.
            if (given < fixedCount)
            {
                SemanticError(
                    $"Function '{name}' expects at least {fixedCount} argument(s) but was given {given}", call.Span);
                return ErrorExpression(call.Span);
            }
        }
        else
        {
            if (given > fixedCount)
            {
                SemanticError($"Function '{name}' expects {fixedCount} argument(s) but was given {given}", call.Span);
                return ErrorExpression(call.Span);
            }

            // Every parameter a call leaves out has to have a compile time default,
            // exactly like a script function's.
            for (int i = given; i < fixedCount; i++)
            {
                if (function.Parameters[i].Default == null)
                {
                    SemanticError(
                        $"Function '{name}' expects {fixedCount} argument(s) but was given {given}", call.Span);
                    return ErrorExpression(call.Span);
                }
            }
        }

        List<ZSharpBoundExpression> arguments = [];
        for (int i = 0; i < given; i++)
        {
            ZSharpBoundExpression argument = BindExpression(call.Arguments[i], scope, selfClass, inStatic);
            if (argument.Type.IsError)
                return argument;

            if (i >= fixedCount)
            {
                // A vararg argument is boxed, so anything that has a boxed form is
                // accepted. An array and a void value have none.
                if (argument.Type.IsArray || argument.Type.IsVoid)
                {
                    SemanticError(
                        $"Argument {i + 1} of '{name}' cannot be passed to a vararg parameter; '{argument.Type.DisplayName}' has no boxed form",
                        call.Arguments[i].Span);
                    return ErrorExpression(call.Span);
                }

                // The picked values of RandomPick are returned as they are, so
                // anything that is not a number would be silently dropped at run time.
                if (ZSharpNativeStatics.IsRandomPick(function.Function) && !argument.Type.IsNumeric)
                {
                    SemanticError(
                        $"Argument {i + 1} of '{name}' must be a number, not '{argument.Type.DisplayName}'",
                        call.Arguments[i].Span);
                    return ErrorExpression(call.Span);
                }

                arguments.Add(argument);
                continue;
            }

            ZSharpParameterInfo parameter = function.Parameters[i];
            if (RejectNullForValueStruct(parameter, argument, $"Argument {i + 1} of '{name}'",
                    call.Arguments[i].Span))
            {
                arguments.Add(argument);
                continue;
            }

            if (!ZSharpConversions.CanImplicitlyConvert(argument.Type, parameter.Type))
            {
                SemanticError(
                    $"Argument {i + 1} of '{name}' is '{parameter.Type.DisplayName}' but got '{argument.Type.DisplayName}'",
                    call.Arguments[i].Span);
            }
            else
            {
                argument = Coerce(argument, parameter.Type, call.Arguments[i].Span);
            }

            arguments.Add(argument);
        }

        // Omitted arguments come from the declaration's default, which is already a
        // constant.
        if (!function.IsVarArg)
        {
            for (int i = given; i < fixedCount; i++)
            {
                ZSharpParameterInfo parameter = function.Parameters[i];
                ZSharpBoundExpression argument = LiteralFromConstant(parameter.Default!, parameter.Span);

                if (!ZSharpConversions.CanImplicitlyConvert(argument.Type, parameter.Type))
                {
                    SemanticError(
                        $"The default value of parameter '{parameter.Name}' of '{name}' is '{argument.Type.DisplayName}' but the parameter is '{parameter.Type.DisplayName}'",
                        parameter.Span);
                }
                else
                {
                    argument = Coerce(argument, parameter.Type, parameter.Span);
                }

                arguments.Add(argument);
            }
        }

        return new ZSharpBoundNativeCall(function, receiver, arguments, function.IsVarArg ? fixedCount : -1,
            call.Span, function.TakesRngStream ? rngName ?? string.Empty : null);
    }

    /// <summary>
    /// <c>Vector2(x, y)</c> and <c>Vector3(x, y, z)</c>, the construction form the
    /// reference declares on both structs. It builds the same value as the literal
    /// syntax, so a mod may use whichever it prefers.
    /// </summary>
    private ZSharpBoundExpression BindVectorConstruction(ZSharpTypeInfo type, ZSharpNameExpression name,
        ZSharpCallExpression call, ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        int expected = type.Kind == ZSharpTypeKind.Vector2 ? 2 : 3;
        if (call.Arguments.Count != expected)
        {
            SemanticError($"'{name.Name}' takes exactly {expected} component(s)", call.Span);
            return ErrorExpression(call.Span);
        }

        List<ZSharpBoundExpression> elements = [];
        for (int i = 0; i < call.Arguments.Count; i++)
        {
            ZSharpBoundExpression element = BindExpression(call.Arguments[i], scope, selfClass, inStatic);
            if (element.Type.IsError)
                return element;

            if (!element.Type.IsNumeric)
            {
                SemanticError($"A vector component must be a number, not '{element.Type.DisplayName}'",
                    call.Arguments[i].Span);
                return ErrorExpression(call.Span);
            }

            elements.Add(Coerce(element, ZSharpTypeInfo.Double, call.Arguments[i].Span));
        }

        return new ZSharpBoundVectorLiteral(type, elements, call.Span);
    }

    /// <summary>
    /// <c>Color(alpha, red, green, blue)</c> and <c>Color(red, green, blue)</c>,
    /// the two constructors the reference declares. The three argument form leaves
    /// alpha at 0, which is what the reference does.
    /// </summary>
    private ZSharpBoundExpression BindColorConstruction(ZSharpNameExpression name, ZSharpCallExpression call,
        ZSharpScope scope, ZSharpClassInfo selfClass, bool inStatic)
    {
        if (call.Arguments.Count is not (3 or 4))
        {
            SemanticError("'Color' takes 3 or 4 components", call.Span);
            return ErrorExpression(call.Span);
        }

        List<ZSharpBoundExpression> components = [];
        for (int i = 0; i < call.Arguments.Count; i++)
        {
            ZSharpBoundExpression component = BindExpression(call.Arguments[i], scope, selfClass, inStatic);
            if (component.Type.IsError)
                return component;

            if (!component.Type.IsIntegral && component.Type.Kind != ZSharpTypeKind.Color)
            {
                SemanticError($"A color component must be an integer, not '{component.Type.DisplayName}'",
                    call.Arguments[i].Span);
                return ErrorExpression(call.Span);
            }

            components.Add(Coerce(component, ZSharpTypeInfo.Int, call.Arguments[i].Span));
        }

        return new ZSharpBoundColorLiteral(components.Count == 4, components, call.Span);
    }

    private ZSharpBoundExpression BindIs(ZSharpIsExpression isExpression, ZSharpScope scope,
        ZSharpClassInfo selfClass, bool inStatic)
    {
        ZSharpBoundExpression operand = BindExpression(isExpression.Operand, scope, selfClass, inStatic);
        if (operand.Type.IsError)
            return operand;

        if (!operand.Type.IsClass && !operand.Type.IsNull)
        {
            SemanticError($"'is' checks a class, but the value is '{operand.Type.DisplayName}'", isExpression.Span);
            return ErrorExpression(isExpression.Span);
        }

        string className = isExpression.ClassName;
        bool known = m_classes.ContainsKey(className) ||
                     (m_definitions != null && m_definitions.Contains(className)) ||
                     ZSharpNativeClasses.IsNativeClassName(className);
        if (!known)
        {
            SemanticError($"Unknown class '{className}' in an 'is' check", isExpression.Span);
            return ErrorExpression(isExpression.Span);
        }

        // A wrapper class is a CLR reference, not an entity handle: there is no run time
        // class to test, and the generated check would not compile. A sector handle is
        // already typed, so the test would be the answer `isValid` gives.
        ZSharpClassInfo? tested = ZSharpNativeClasses.Resolve(className) is { IsClass: true } nativeClass
            ? nativeClass.Class
            : null;

        if (operand.Type.Class?.ClrName != null || tested?.ClrName != null)
        {
            SemanticError($"'is' cannot test the native handle class '{className}'; check 'if (value)' instead",
                isExpression.Span);
            return ErrorExpression(isExpression.Span);
        }

        return new ZSharpBoundIs(operand, className, isExpression.Span);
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
            if (operand.Type.IsClass)
            {
                // An upcast cannot fail, so it needs no run time check: the object is
                // already of that class or a subclass of it and the handle does not
                // change. A downcast, or a cast between unrelated classes, is checked
                // where it is used and yields null when it does not match.
                if (operand.Type.Class != null && target.Class != null &&
                    ZSharpConversions.IsAssignableToClass(operand.Type.Class, target.Class))
                {
                    return operand;
                }

                // A wrapper class is a CLR reference, not an entity handle: there is
                // no run time cast to emit between it and a ZEntityRef, and emitting
                // one would fail the whole assembly instead of this expression.
                if (target.Class?.ClrName != null || operand.Type.Class?.ClrName != null)
                {
                    SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{target.DisplayName}'", span);
                    return ErrorExpression(span);
                }

                return new ZSharpBoundCast(operand, target, span);
            }

            if (operand.Type.IsNull)
                return new ZSharpBoundCast(operand, target, span);

            SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{target.DisplayName}'", span);
            return ErrorExpression(span);
        }

        if (target.IsNumeric || target.Kind is ZSharpTypeKind.Bool or ZSharpTypeKind.Color)
        {
            if (operand.Type.IsNumeric || operand.Type.Kind is ZSharpTypeKind.Bool or ZSharpTypeKind.Color)
                return new ZSharpBoundCast(operand, target, span);

            SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{target.DisplayName}'", span);
            return ErrorExpression(span);
        }

        SemanticError($"Cannot cast '{operand.Type.DisplayName}' to '{target.DisplayName}'", span);
        return ErrorExpression(span);
    }
}
