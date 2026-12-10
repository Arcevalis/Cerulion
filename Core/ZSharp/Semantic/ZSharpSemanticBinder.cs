using System.Collections.Generic;
using Cerulion.Resources.Definitions.CVarInfo;
using Cerulion.ZSharp.Ast;
using Cerulion.ZSharp.Binding;
using Cerulion.ZSharp.Diagnostics;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// Turns a parsed script into the typed tree the compiler backend consumes. All
/// type and scope rules live here; the backend never has to ask a question about
/// the language.
/// </summary>
/// <remarks>
/// Errors never throw. A member that does not type check keeps its actor
/// definition (that is the lowering pass's result) but marks the class as not
/// executable, and one bad class never stops the others.
/// </remarks>
public sealed partial class ZSharpSemanticBinder
{
    private const int MaxStatementDepth = 128;
    private const int MaxInheritanceDepth = 256;

    private readonly ZSharpDiagnosticBag m_diagnostics;
    private readonly IDefinitionSink? m_definitions;
    private readonly IReadOnlyDictionary<string, CVarInfo>? m_cvars;
    private readonly Dictionary<string, ZSharpClassInfo> m_classes = new(System.StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ZSharpBoundClass> m_boundByName = new(System.StringComparer.OrdinalIgnoreCase);
    private readonly ZSharpConstantEvaluator m_constants;

    private ZSharpScript m_script = new();
    private int m_statementDepth;
    private int m_loopDepth;
    private int m_switchDepth;
    private bool m_currentClassFailed;
    private bool m_inStateCode;
    private ZSharpTypeInfo m_returnType = ZSharpTypeInfo.Void;
    private ZSharpBoundClass? m_currentBoundClass;

    /// <summary>
    /// A member reference that reaches into another script class. That class may
    /// still fail to bind, and a class that fails has no generated type, so the
    /// reference has to be rejected instead of emitted: one unresolvable access
    /// would otherwise fail the whole generated assembly and stop every class in
    /// the mod, not just the broken one.
    /// </summary>
    private readonly record struct CrossClassReference(ZSharpBoundClass Owner, ZSharpClassInfo Target,
        ZSharpSpan Span);

    private readonly List<CrossClassReference> m_crossClassReferences = [];

    public ZSharpSemanticBinder(ZSharpDiagnosticBag diagnostics, IDefinitionSink? definitions = null,
        IReadOnlyDictionary<string, CVarInfo>? cvars = null)
    {
        m_diagnostics = diagnostics;
        m_definitions = definitions;
        m_cvars = cvars;
        m_constants = new ZSharpConstantEvaluator(LookupConstant);
    }

    private ZSharpConstantValue? LookupConstant(string name) =>
        m_script.ConstantLookup.TryGetValue(name, out ZSharpConstantValue? value) ? value : null;

    public ZSharpBoundTree Bind(ZSharpScript script, IReadOnlyList<ZSharpSourceFile> sources)
    {
        m_script = script;
        m_classes.Clear();
        m_boundByName.Clear();
        m_crossClassReferences.Clear();
        m_currentBoundClass = null;

        List<ZSharpClassDecl> declarations = UniqueDeclarations(script);
        if (declarations.Count == 0)
            return new ZSharpBoundTree([], sources);

        CreateClassInfos(declarations);
        ResolveBaseClasses(declarations);
        DeclareMembers(declarations);
        ValidateOverrides(declarations);

        List<ZSharpBoundClass> bound = BindMembers(declarations);
        RejectUncompilableReferences();
        AssignBehaviorSlots(bound);
        AssignSaveLayout(bound);
        AssignCodegenNames(bound);

        return new ZSharpBoundTree(bound, sources);
    }

    /// <summary>
    /// A duplicated class name keeps the last declaration, matching the DECORATE
    /// lowering where the later definition replaces the earlier one.
    /// </summary>
    private static List<ZSharpClassDecl> UniqueDeclarations(ZSharpScript script)
    {
        List<ZSharpClassDecl> result = [];
        Dictionary<string, int> indexByName = new(System.StringComparer.OrdinalIgnoreCase);

        foreach (var declaration in script.Classes)
        {
            if (indexByName.TryGetValue(declaration.Name, out int index))
                result[index] = declaration;
            else
            {
                indexByName[declaration.Name] = result.Count;
                result.Add(declaration);
            }
        }

        return result;
    }

    private void CreateClassInfos(List<ZSharpClassDecl> declarations)
    {
        // Class indices are allocated in source order; the code generator uses
        // them only to keep generated names stable, never as an inheritance key.
        int index = 0;
        foreach (var declaration in declarations)
        {
            m_classes[declaration.Name] = new ZSharpClassInfo(declaration.Name, declaration.Span, null,
                isNative: false, classIndex: index++);
        }
    }

    private void ResolveBaseClasses(List<ZSharpClassDecl> declarations)
    {
        foreach (var declaration in declarations)
        {
            ZSharpClassInfo info = m_classes[declaration.Name];
            info.BaseClass = ResolveBaseClass(declaration, info);
            info.IsAbstract = declaration.IsAbstract;
        }

        // The kind belongs to the native root, so it is read from there rather than
        // copied from the immediate parent. Copying in source order would misclassify
        // a class whose script parent is declared later in the file, because that
        // parent still holds the default kind at that point. Walking to the root is
        // order independent and needs no fixed point iteration.
        foreach (var declaration in declarations)
        {
            ZSharpClassInfo info = m_classes[declaration.Name];
            info.Kind = ResolveKind(info);
        }

        DetectInheritanceCycles(declarations);
    }

    /// <summary>
    /// The kind of a class is the kind of the nearest ancestor that has one: the native
    /// event handler or status bar root, or <c>Actor</c> when there is none. Reading the
    /// nearest one rather than the immediate parent keeps the result independent of
    /// declaration order, because an unresolved script parent still reads as
    /// <c>Actor</c> but the native root behind it does not.
    /// </summary>
    private static ZSharpClassKind ResolveKind(ZSharpClassInfo info)
    {
        ZSharpClassInfo? current = info;

        for (int depth = 0; current != null && depth < MaxInheritanceDepth; depth++)
        {
            if (current.Kind != ZSharpClassKind.Actor)
                return current.Kind;

            current = current.BaseClass;
        }

        return ZSharpClassKind.Actor;
    }

    private ZSharpClassInfo ResolveBaseClass(ZSharpClassDecl declaration, ZSharpClassInfo info)
    {
        string? parent = declaration.ParentName;

        // No parent, or an explicit Actor, both mean the native actor root.
        if (string.IsNullOrEmpty(parent) || parent.Equals("Actor", System.StringComparison.OrdinalIgnoreCase))
            return ZSharpNativeClasses.Actor;

        // An event handler is not an actor: it has no definition and is registered
        // with the world instead. It is a valid executable script class.
        if (ZSharpNativeClasses.IsEventHandlerParent(parent))
            return ZSharpNativeClasses.EventHandler;

        // A status bar is a world level object too, but it owns a part of the HUD
        // rather than reacting to events.
        if (ZSharpNativeClasses.IsStatusBarParent(parent))
            return ZSharpNativeClasses.BaseStatusBar;

        // A weapon is an actor: its class runs on the hidden entity the engine keeps
        // for it, so it is the same kind as any other actor class.
        if (ZSharpNativeClasses.IsWeaponParent(parent))
            return ZSharpNativeClasses.Weapon;

        if (parent.Equals("Object", System.StringComparison.OrdinalIgnoreCase))
        {
            SemanticError("Classes derived from Object are not supported; only actors can run", declaration.Span);
            info.IsExecutable = false;
            return ZSharpNativeClasses.Object;
        }

        if (m_classes.TryGetValue(parent, out ZSharpClassInfo? scriptParent))
            return scriptParent;

        // A DECORATE parent keeps its own definition, but a weapon parent is an
        // actor whose ZScript surface is the native Weapon class: a script class that
        // extends Pistol reads AmmoUse1 and the rest the way the reference lets it.
        if (m_definitions != null && m_definitions.Contains(parent))
            return m_definitions.IsWeapon(parent) ? ZSharpNativeClasses.Weapon : ZSharpNativeClasses.Actor;

        // The lowering pass already reports an unknown parent as ZS0008. Here the
        // class simply cannot execute.
        info.IsExecutable = false;
        return ZSharpNativeClasses.Actor;
    }

    private void DetectInheritanceCycles(List<ZSharpClassDecl> declarations)
    {
        foreach (var declaration in declarations)
        {
            ZSharpClassInfo info = m_classes[declaration.Name];
            HashSet<ZSharpClassInfo> visited = [];
            ZSharpClassInfo? current = info;
            int guard = 0;

            while (current != null)
            {
                if (!visited.Add(current))
                {
                    if (current.IsNative)
                        break;

                    SemanticError($"Class '{info.Name}' has a circular inheritance chain", declaration.Span);
                    info.IsExecutable = false;
                    break;
                }

                current = current.BaseClass;

                if (++guard > MaxInheritanceDepth)
                {
                    SemanticError($"Class '{info.Name}' has an inheritance chain deeper than {MaxInheritanceDepth}",
                        declaration.Span);
                    info.IsExecutable = false;
                    break;
                }
            }
        }
    }

    private void DeclareMembers(List<ZSharpClassDecl> declarations)
    {
        foreach (var declaration in declarations)
        {
            ZSharpClassInfo info = m_classes[declaration.Name];

            if (declaration.HasErrors || declaration.HasUncompilableMembers)
                info.IsExecutable = false;

            int fieldSlot = 0;
            foreach (var fieldDecl in declaration.Fields)
            {
                ZSharpTypeInfo type = ResolveType(fieldDecl.Type);
                if (type.IsError)
                {
                    info.IsExecutable = false;
                    continue;
                }

                if (type.IsVoid)
                {
                    SemanticError($"Field '{fieldDecl.Name}' cannot have type void", fieldDecl.Span);
                    info.IsExecutable = false;
                    continue;
                }

                // An instance field is part of the class's script state, so its type has
                // to be one the save can write. A wrapper class that is not a geometry
                // handle has no serialized form (it reads the live world, or an object
                // whose identity does not survive a load), and emitting one would fail
                // the whole assembly instead of this class. A status bar is rebuilt from
                // the live world and is never saved, so its fields are its own business.
                if (!fieldDecl.IsStatic && info.Kind != ZSharpClassKind.StatusBar && type.IsClass &&
                    type.Class is { ClrName: not null } wrapper && wrapper.Handle == ZSharpHandleKind.None)
                {
                    SemanticError(
                        $"Field '{fieldDecl.Name}' of type '{wrapper.Name}' cannot be saved; only Sector, Line and Side handles can",
                        fieldDecl.Span);
                    info.IsExecutable = false;
                    continue;
                }

                ZSharpFieldInfo field = new(fieldDecl.Name, info, type, fieldDecl.IsStatic,
                    (fieldDecl.Modifiers & (ZSharpMemberModifier.ReadOnly | ZSharpMemberModifier.Const)) != 0,
                    (fieldDecl.Modifiers & ZSharpMemberModifier.Private) != 0,
                    (fieldDecl.Modifiers & ZSharpMemberModifier.Protected) != 0,
                    fieldDecl.Initializer, fieldSlot, ZSharpNativeField.None, fieldDecl.Span);

                if (!info.TryAddField(field))
                {
                    SemanticError($"Field '{fieldDecl.Name}' is declared more than once in class '{info.Name}'",
                        fieldDecl.Span);
                    info.IsExecutable = false;
                    continue;
                }

                fieldSlot++;
            }

            int methodSlot = 0;
            foreach (var methodDecl in declaration.Methods)
            {
                ZSharpTypeInfo returnType = ResolveType(methodDecl.ReturnType);
                List<ZSharpParameterInfo> parameters = [];
                bool signatureOk = !returnType.IsError;

                foreach (var parameterDecl in methodDecl.Parameters)
                {
                    ZSharpTypeInfo parameterType = ResolveType(parameterDecl.Type);
                    if (parameterType.IsError || parameterType.IsVoid)
                    {
                        signatureOk = false;
                        continue;
                    }

                    // A default has to be a compile time constant, so a call that
                    // leaves the argument out never evaluates anything at run time.
                    ZSharpConstantValue? defaultValue = null;
                    if (parameterDecl.DefaultValue != null &&
                        (!m_constants.TryEvaluate(parameterDecl.DefaultValue, out defaultValue, out string? error) ||
                         defaultValue == null))
                    {
                        SemanticError(
                            $"The default value of parameter '{parameterDecl.Name}' is not a constant: {error}",
                            parameterDecl.DefaultValue.Span);
                        signatureOk = false;
                        continue;
                    }

                    // An out parameter is written through by the callee, so it has to be an
                    // object: this engine shares the object rather than passing a reference to
                    // the caller's storage, which generated C# cannot name. A value type would
                    // be a copy and the write would be lost, so it is refused instead.
                    if (parameterDecl.IsOut && !parameterType.IsClass)
                    {
                        SemanticError(
                            $"Parameter '{parameterDecl.Name}' is declared out, which this engine only supports for an object type, not '{parameterType.DisplayName}'",
                            parameterDecl.Span);
                        signatureOk = false;
                        continue;
                    }

                    parameters.Add(new ZSharpParameterInfo(parameterDecl.Name, parameterType, parameterDecl.Span,
                        defaultValue, parameterDecl.IsOut));
                }

                if (!signatureOk)
                {
                    info.IsExecutable = false;
                    continue;
                }

                ZSharpMethodInfo method = new(methodDecl.Name, info, returnType, parameters, methodDecl.IsStatic,
                    methodDecl.IsVirtual, methodDecl.IsOverride,
                    (methodDecl.Modifiers & ZSharpMemberModifier.Final) != 0,
                    (methodDecl.Modifiers & ZSharpMemberModifier.Private) != 0,
                    (methodDecl.Modifiers & ZSharpMemberModifier.Protected) != 0,
                    methodDecl.Body, methodSlot, ZSharpNativeMethod.None, methodDecl.Span);

                if (!info.TryAddMethod(method))
                {
                    SemanticError($"Function '{methodDecl.Name}' is declared more than once in class '{info.Name}'",
                        methodDecl.Span);
                    info.IsExecutable = false;
                    continue;
                }

                methodSlot++;

                if (methodDecl.IsNative || methodDecl.IsAbstract || methodDecl.Body == null)
                    info.IsExecutable = false;
            }
        }
    }

    private static bool IsOverridable(ZSharpMethodInfo method) =>
        (method.IsVirtual || method.IsOverride || method.IsAbstract) && !method.IsFinal;

    private void ValidateOverrides(List<ZSharpClassDecl> declarations)
    {
        foreach (var declaration in declarations)
        {
            ZSharpClassInfo info = m_classes[declaration.Name];

            // A class that already cannot run (unknown parent, native member,
            // inline state code) would only produce follow up noise here.
            if (!IsEffectivelyExecutable(info))
                continue;

            foreach (var method in info.Methods)
            {
                ZSharpMethodInfo? inherited = info.BaseClass?.FindMethod(method.Name);

                if (method.IsStatic)
                {
                    if (method.IsVirtual || method.IsOverride)
                    {
                        SemanticError($"Function '{method.Name}' is static and cannot be virtual or override",
                            method.Span);
                        info.IsExecutable = false;
                    }

                    continue;
                }

                if (method.IsVirtual && method.IsOverride)
                {
                    SemanticError($"Function '{method.Name}' cannot be both virtual and override", method.Span);
                    info.IsExecutable = false;
                    continue;
                }

                if (method.IsOverride)
                {
                    // Initialize is the engine's hook for field initializers, not a
                    // virtual a class can replace: overriding it would also skip the
                    // base class's initializers. The generator has no override slot
                    // for it either (CS0115).
                    if (method.Name.Equals("Initialize", System.StringComparison.OrdinalIgnoreCase))
                    {
                        SemanticError(
                            "Function 'Initialize' cannot be overridden; use field initializers or PostBeginPlay",
                            method.Span);
                        info.IsExecutable = false;
                        continue;
                    }

                    if (inherited == null)
                    {
                        SemanticError(
                            $"Function '{method.Name}' is marked override but no base class declares it", method.Span);
                        info.IsExecutable = false;
                        continue;
                    }

                    if (!IsOverridable(inherited))
                    {
                        SemanticError(
                            $"Function '{method.Name}' overrides an inherited function that is neither virtual nor abstract",
                            method.Span);
                        info.IsExecutable = false;
                        continue;
                    }

                    if (!method.MatchesSignature(inherited))
                    {
                        SemanticError(
                            $"Function '{method.Name}' does not match the signature it overrides ({DescribeMethod(inherited)})",
                            method.Span);
                        info.IsExecutable = false;
                    }

                    continue;
                }

                if (inherited != null && IsOverridable(inherited))
                {
                    SemanticError($"Function '{method.Name}' overrides an inherited function and needs the override modifier",
                        method.Span);
                    info.IsExecutable = false;
                }
            }
        }
    }

    private static string DescribeMethod(ZSharpMethodInfo method)
    {
        System.Text.StringBuilder builder = new();
        builder.Append(method.ReturnType.DisplayName);
        builder.Append(' ');
        builder.Append(method.Name);
        builder.Append('(');

        for (int i = 0; i < method.Parameters.Count; i++)
        {
            if (i > 0)
                builder.Append(", ");

            builder.Append(method.Parameters[i].Type.DisplayName);
        }

        builder.Append(')');
        return builder.ToString();
    }

    private List<ZSharpBoundClass> BindMembers(List<ZSharpClassDecl> declarations)
    {
        List<ZSharpBoundClass> result = [];

        foreach (var declaration in declarations)
        {
            ZSharpClassInfo info = m_classes[declaration.Name];
            ZSharpBoundClass bound = new(declaration.Name, info);
            result.Add(bound);
            m_boundByName[declaration.Name] = bound;
        }

        for (int i = 0; i < result.Count; i++)
        {
            ZSharpBoundClass bound = result[i];
            if (!IsEffectivelyExecutable(bound.Info))
                continue;

            m_currentClassFailed = false;
            m_currentBoundClass = bound;
            BindFields(bound);
            BindMethods(bound);
            BindStateCode(bound, declarations[i]);
            m_currentBoundClass = null;

            if (m_currentClassFailed)
                bound.Info.IsExecutable = false;
        }

        return result;
    }

    /// <summary>
    /// Records a reference to a member of another script class so it can be
    /// checked once every class has been bound.
    /// </summary>
    private void RecordCrossClassReference(ZSharpClassInfo target, ZSharpSpan span)
    {
        ZSharpBoundClass? owner = m_currentBoundClass;
        if (owner == null || target.IsNative || ReferenceEquals(owner.Info, target))
            return;

        m_crossClassReferences.Add(new CrossClassReference(owner, target, span));
    }

    /// <summary>
    /// Rejects a reference to a class that did not compile. Binding runs in
    /// declaration order but a class can be referenced before it is bound, so
    /// this runs afterwards and repeats until it settles: a class that stops
    /// compiling because of the reference it makes also stops its own callers.
    /// </summary>
    private void RejectUncompilableReferences()
    {
        bool changed = true;
        while (changed)
        {
            changed = false;

            foreach (var reference in m_crossClassReferences)
            {
                if (!reference.Owner.Info.IsExecutable || IsEffectivelyExecutable(reference.Target))
                    continue;

                SemanticError(
                    $"Class '{reference.Target.Name}' did not compile, so it cannot be used here", reference.Span);
                reference.Owner.Info.IsExecutable = false;
                changed = true;
            }
        }
    }

    private void BindFields(ZSharpBoundClass bound)
    {
        ZSharpClassInfo info = bound.Info;

        foreach (var field in info.Fields)
        {
            ZSharpBoundExpression? initializer = null;
            if (field.Initializer != null)
            {
                ZSharpScope scope = new();
                m_returnType = ZSharpTypeInfo.Void;
                initializer = BindExpression(field.Initializer, scope, info, field.IsStatic);

                if (!initializer.Type.IsError && !ZSharpConversions.CanImplicitlyConvert(initializer.Type, field.Type))
                {
                    SemanticError(
                        $"Field '{field.Name}' is '{field.Type.DisplayName}' but its initializer is '{initializer.Type.DisplayName}'",
                        field.Initializer.Span);
                }
                else
                {
                    initializer = Coerce(initializer, field.Type, field.Initializer.Span);
                }
            }

            bound.Fields.Add(new ZSharpBoundField(field, initializer));
        }
    }

    private void BindMethods(ZSharpBoundClass bound)
    {
        ZSharpClassInfo info = bound.Info;

        foreach (var method in info.Methods)
        {
            if (method.Body == null)
                continue;

            m_returnType = method.ReturnType;
            m_loopDepth = 0;
            m_switchDepth = 0;
            m_statementDepth = 0;

            ZSharpScope scope = new();
            foreach (var parameter in method.Parameters)
            {
                if (scope.Declare(parameter.Name, parameter.Type, isParameter: true, parameter.Span) == null)
                    SemanticError($"Parameter '{parameter.Name}' is declared more than once", parameter.Span);
            }

            ZSharpBoundBlock body = BindBlock(method.Body, scope, info, method.IsStatic);
            bound.Methods.Add(new ZSharpBoundMethod(method, body));

            if (!method.ReturnType.IsVoid && !method.ReturnType.IsError && !AlwaysReturns(body))
            {
                SemanticError($"Function '{method.Name}' must return a value on every path", method.Span);
            }
        }
    }

    /// <summary>
    /// Binds each inline state code block as a synthetic bool method. The block
    /// runs in the class's instance scope, so <c>self</c> and instance members
    /// work exactly as they do in Tick.
    /// </summary>
    private void BindStateCode(ZSharpBoundClass bound, ZSharpClassDecl declaration)
    {
        if (declaration.States == null)
            return;

        foreach (ZSharpStateElement element in declaration.States.Elements)
        {
            if (element is not ZSharpStateFrame frame || frame.Code == null)
                continue;

            if (frame.Action != null)
            {
                SemanticError(
                    $"A state frame in class '{declaration.Name}' has both an action function and a code block; use one or the other",
                    frame.Span);
                continue;
            }

            m_returnType = ZSharpTypeInfo.Bool;
            m_inStateCode = true;
            m_loopDepth = 0;
            m_switchDepth = 0;
            m_statementDepth = 0;

            // The block can read `invoker`, the object that owns the state. It is the
            // same handle as `self` for an actor state, and M3d gives it the weapon
            // for an overlay state, where `self` stays the player. It is a real
            // parameter of the generated method, so the block reaches it by name.
            ZSharpScope scope = new ZSharpScope();
            ZSharpLocalInfo? invoker = scope.Declare("invoker", bound.Info.Type, isParameter: true, frame.Span);
            if (invoker != null)
                invoker.CodegenName = "invoker";

            ZSharpBoundBlock body = BindBlock(frame.Code, scope, bound.Info, inStatic: false);
            bound.StateCodes.Add(new ZSharpBoundStateCode(frame.CodeIndex, frame.Span, body));
            m_inStateCode = false;
        }
    }

    /// <summary>
    /// Conservative definite return analysis. It only accepts paths it can prove,
    /// and code generation appends a default return as a second line of defence
    /// so a missed case can never fail the whole C# compilation.
    /// </summary>
    private static bool AlwaysReturns(ZSharpBoundStatement statement)
    {
        switch (statement)
        {
            case ZSharpBoundReturn:
                return true;
            case ZSharpBoundBlock block:
                foreach (var child in block.Statements)
                {
                    if (AlwaysReturns(child))
                        return true;
                }

                return false;
            case ZSharpBoundIf @if:
                return @if.Else != null && AlwaysReturns(@if.Then) && AlwaysReturns(@if.Else);
            case ZSharpBoundWhile @while:
                // `while (true) { return ...; }` never leaves the loop, so it
                // returns whenever the body cannot break out of it.
                return IsAlwaysTrue(@while.Condition) && !ContainsBreak(@while.Body);
            case ZSharpBoundFor @for:
                return (@for.Condition == null || IsAlwaysTrue(@for.Condition)) && !ContainsBreak(@for.Body);
            case ZSharpBoundDoWhile @do:
                return AlwaysReturns(@do.Body) ||
                       (IsAlwaysTrue(@do.Condition) && !ContainsBreak(@do.Body));
            case ZSharpBoundSwitch @switch:
                {
                    if (@switch.Cases.Count == 0)
                        return false;

                    bool hasDefault = false;
                    foreach (var switchCase in @switch.Cases)
                    {
                        if (switchCase.Value == null)
                            hasDefault = true;

                        bool returns = false;
                        foreach (var child in switchCase.Statements)
                        {
                            if (AlwaysReturns(child))
                            {
                                returns = true;
                                break;
                            }
                        }

                        if (!returns)
                            return false;
                    }

                    return hasDefault;
                }
            default:
                return false;
        }
    }

    /// <summary>Whether an expression is a constant that is always true.</summary>
    private static bool IsAlwaysTrue(ZSharpBoundExpression expression) => expression switch
    {
        ZSharpBoundLiteral { IsBoolean: true } literal => literal.Boolean,
        ZSharpBoundLiteral literal when literal.Type.Kind == ZSharpTypeKind.Int => literal.Integer != 0,
        _ => false
    };

    /// <summary>
    /// Whether a statement can break out of the loop it belongs to. A break inside
    /// a nested loop or switch belongs to that statement, but treating it as a
    /// possible exit is the conservative answer, which is what this analysis needs.
    /// </summary>
    private static bool ContainsBreak(ZSharpBoundStatement statement)
    {
        switch (statement)
        {
            case ZSharpBoundBreak:
                return true;
            case ZSharpBoundBlock block:
                foreach (var child in block.Statements)
                {
                    if (ContainsBreak(child))
                        return true;
                }

                return false;
            case ZSharpBoundIf @if:
                return ContainsBreak(@if.Then) || (@if.Else != null && ContainsBreak(@if.Else));
            case ZSharpBoundWhile @while:
                return ContainsBreak(@while.Body);
            case ZSharpBoundDoWhile @do:
                return ContainsBreak(@do.Body);
            case ZSharpBoundFor @for:
                return ContainsBreak(@for.Body);
            case ZSharpBoundSwitch @switch:
                foreach (var switchCase in @switch.Cases)
                {
                    foreach (var child in switchCase.Statements)
                    {
                        if (ContainsBreak(child))
                            return true;
                    }
                }

                return false;
            default:
                return false;
        }
    }

    /// <summary>
    /// Executability is inherited: a class whose ancestor cannot execute cannot
    /// either, because the generated base class would be missing members.
    /// </summary>
    private static bool IsEffectivelyExecutable(ZSharpClassInfo info)
    {
        ZSharpClassInfo? current = info;
        int guard = 0;
        while (current != null && !current.IsNative)
        {
            if (!current.IsExecutable)
                return false;

            current = current.BaseClass;

            if (++guard > MaxInheritanceDepth)
                return false;
        }

        return true;
    }

    private static void AssignCodegenNames(List<ZSharpBoundClass> bound)
    {
        HashSet<ZSharpBoundClass> assigned = [];

        // Ancestors first: an override inherits the base implementation's name so
        // C# virtual dispatch works, and that name has to exist already.
        void Assign(ZSharpBoundClass boundClass)
        {
            if (!assigned.Add(boundClass))
                return;

            if (boundClass.BehaviorBase != null)
                Assign(boundClass.BehaviorBase);

            string prefix = boundClass.Slot.ToString(System.Globalization.CultureInfo.InvariantCulture);
            string owner = Compilation.ZSharpGeneratedContract.ClassName(boundClass.Slot);

            foreach (var field in boundClass.Fields)
            {
                field.Field.CodegenName = $"F{prefix}_{field.Field.Slot}";
                field.Field.CodegenOwner = owner;
            }

            foreach (var method in boundClass.Methods)
            {
                method.Method.CodegenOwner = owner;

                if (method.Method.CodegenName.Length > 0)
                    continue;

                if (method.Method.IsOverride)
                {
                    ZSharpMethodInfo? baseMethod = boundClass.Info.BaseClass?.FindMethod(method.Method.Name);
                    if (baseMethod is { Native: ZSharpNativeMethod.None } && baseMethod.CodegenName.Length > 0)
                    {
                        method.Method.CodegenName = baseMethod.CodegenName;

                        // An override is dispatched through the class that declared
                        // the implementation, so the cast names that class.
                        method.Method.CodegenOwner = baseMethod.CodegenOwner;
                        continue;
                    }
                }

                method.Method.CodegenName = $"M{prefix}_{method.Method.Slot}";
            }
        }

        foreach (var boundClass in bound)
        {
            if (boundClass.HasOwnBehavior)
                Assign(boundClass);
        }
    }

    private void AssignBehaviorSlots(List<ZSharpBoundClass> bound)
    {
        int slot = 0;
        foreach (var boundClass in bound)
        {
            if (IsEffectivelyExecutable(boundClass.Info) &&
                (boundClass.Fields.Count > 0 || boundClass.Methods.Count > 0 || boundClass.StateCodes.Count > 0))
            {
                boundClass.Slot = slot++;
            }
        }

        // Ensure every class's own members were named before ancestors are used
        // as a behavior owner.
        foreach (var boundClass in bound)
        {
            if (boundClass.Slot >= 0)
            {
                boundClass.BehaviorOwner = boundClass;
                boundClass.BehaviorBase = FindAncestorWithBehavior(boundClass.Info.BaseClass);
            }
            else if (IsEffectivelyExecutable(boundClass.Info))
            {
                boundClass.BehaviorOwner = FindAncestorWithBehavior(boundClass.Info.BaseClass);
            }
        }
    }

    /// <summary>
    /// Records the save layout signature each generated class publishes. A class that
    /// has no generated type of its own has no layout either: it keeps its base's,
    /// because its instances are base instances.
    /// </summary>
    private static void AssignSaveLayout(List<ZSharpBoundClass> bound)
    {
        foreach (var boundClass in bound)
        {
            if (boundClass.HasOwnBehavior)
                boundClass.SaveLayoutSignature = ZSharpSaveLayout.SignatureOf(boundClass);
        }
    }

    private ZSharpBoundClass? FindAncestorWithBehavior(ZSharpClassInfo? baseInfo)
    {
        ZSharpClassInfo? current = baseInfo;
        int guard = 0;

        while (current != null && guard++ < MaxInheritanceDepth)
        {
            if (m_boundByName.TryGetValue(current.Name, out ZSharpBoundClass? bound) && bound.HasOwnBehavior)
                return bound;

            current = current.BaseClass;
        }

        return null;
    }

    private ZSharpTypeInfo ResolveType(ZSharpTypeName name)
    {
        ZSharpTypeInfo? primitive = ZSharpNativeClasses.Resolve(name.Name);
        if (primitive != null)
            return primitive;

        if (m_classes.TryGetValue(name.Name, out ZSharpClassInfo? scriptClass))
            return scriptClass.Type;

        if (m_definitions != null && m_definitions.Contains(name.Name))
            return ZSharpNativeClasses.ActorType;

        SemanticError($"Unknown type '{name.Name}'", name.Span);
        return ZSharpTypeInfo.Error;
    }

    private void SemanticError(string message, ZSharpSpan span)
    {
        m_diagnostics.Error(ZSharpDiagnosticCode.SemanticError, message, span);
        m_currentClassFailed = true;
    }

    /// <summary>
    /// Refuses a null literal where a struct value is expected. Only an <c>out</c> parameter
    /// may take one (the reference's own <c>out FLineTraceData data = null</c>), because a
    /// null passed by value would give the callee an object the first field read faults on.
    /// </summary>
    private bool RejectNullForValueStruct(ZSharpParameterInfo parameter, ZSharpBoundExpression argument,
        string description, ZSharpSpan span)
    {
        if (!argument.Type.IsNull || parameter.IsOut || parameter.Type.Class is not { IsValueStruct: true } valueStruct)
            return false;

        SemanticError($"{description} is '{valueStruct.Name}', a value that cannot be null", span);
        return true;
    }

    private static ZSharpBoundError ErrorExpression(ZSharpSpan span) => new(span);

    private static ZSharpBoundLiteral LiteralFromConstant(ZSharpConstantValue constant, ZSharpSpan span) =>
        constant.Kind switch
        {
            ZSharpConstantValue.ValueKind.Integer => ZSharpBoundLiteral.FromInteger(constant.Integer, span),
            ZSharpConstantValue.ValueKind.Double => ZSharpBoundLiteral.FromDouble(constant.Real, span),
            ZSharpConstantValue.ValueKind.Boolean => ZSharpBoundLiteral.FromBoolean(constant.Integer != 0, span),
            ZSharpConstantValue.ValueKind.Null => ZSharpBoundLiteral.FromNull(span),
            _ => ZSharpBoundLiteral.FromString(constant.Text, span)
        };

    private static bool CanAccess(ZSharpMemberInfo member, ZSharpClassInfo from)
    {
        if (member.IsPrivateMember)
            return ReferenceEquals(member.DeclaringClass, from);

        if (member.IsProtectedMember)
            return from.IsDescendantOf(member.DeclaringClass);

        return true;
    }
}
