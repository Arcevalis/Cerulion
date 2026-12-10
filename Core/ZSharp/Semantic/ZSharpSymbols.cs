using System.Collections.Generic;
using Cerulion.ZSharp.Ast;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// Native actor members M1 can execute. The compiler maps each one to a fixed
/// expression, so no reflection or name lookup happens at run time.
/// </summary>
public enum ZSharpNativeField
{
    None,
    Health,
    Position,
    Angle,
    Velocity,
    Target,
    Owner,
    Radius,
    Height,
    Scale,
    FloorZ,
    CeilingZ,
    Solid,
    Shootable,
    Invisible,
    Dropped,
    Special,
    IsMonster,

    /// <summary>The <c>Thing</c> of a <c>WorldEvent</c>, which is not an entity field.</summary>
    WorldEventThing,

    /// <summary>True when the world was loaded from a save, for <c>WorldLoaded</c>.</summary>
    WorldEventIsSaveGame,

    /// <summary>True when a hub level is re-entered. Always false in this engine.</summary>
    WorldEventIsReopen,

    // ── PlayerInfo ──────────────────────────────────────────────────────────

    /// <summary>The player's body, as a handle.</summary>
    PlayerInfoMo,

    PlayerInfoHealth,
    PlayerInfoArmor,

    // ── RenderEvent ─────────────────────────────────────────────────────────

    RenderEventViewPos,
    RenderEventViewAngle,
    RenderEventViewPitch,
    RenderEventViewRoll,
    RenderEventFracTic,
    RenderEventCamera,

    /// <summary>The player a status bar draws for, which the engine attaches.</summary>
    StatusBarCPlayer,

    // ── Actor ───────────────────────────────────────────────────────────────

    /// <summary>The <c>PlayerInfo</c> of the player whose body this is, or null.</summary>
    ActorPlayer,

    // ── PSprite ─────────────────────────────────────────────────────────────

    PSpriteId,
    PSpriteOwner,
    PSpriteCaller,
    PSpriteX,
    PSpriteY,
    PSpriteAlpha,
    PSpriteScale,
    PSpriteTics,
    PSpriteSprite,
    PSpriteFrame,

    // ── Weapon ──────────────────────────────────────────────────────────────
    // A weapon class is DECORATE side, so these read the definition's
    // WeaponProperty through the holder the handle resolves to. They are read
    // only: the property belongs to every instance of the class.

    WeaponAmmoType1,
    WeaponAmmoType2,
    WeaponAmmoUse1,
    WeaponAmmoUse2,
    WeaponAmmoGive1,
    WeaponAmmoGive2,
    WeaponMinSelAmmo1,
    WeaponMinSelAmmo2,
    WeaponKickBack,
    WeaponBobSpeed,
    WeaponBobRangeX,
    WeaponBobRangeY,
    WeaponReadySound,
    WeaponUpSound,
    WeaponSelectionOrder,
    WeaponSlotNumber,
    WeaponSisterWeapon
}

/// <summary>
/// Native actor functions M1 can execute. The three overridable hooks are
/// dispatched by the engine; the rest are direct calls.
/// </summary>
public enum ZSharpNativeMethod
{
    None,
    Tick,
    PostBeginPlay,
    Initialize,
    IsDead,
    ALog,
    SetSize,
    GiveInventory,
    TakeInventory,
    SetOrigin,
    Spawn,
    Destroy,
    ThinkerIteratorCreate,
    ThinkerIteratorNext,

    /// <summary>The inventory effect hook, dispatched once per tic for a held item.</summary>
    DoEffect,

    /// <summary>The teardown hook, dispatched before the entity id is invalidated.</summary>
    OnDestroy,

    // ── Status bar hooks ────────────────────────────────────────────────────
    // A status bar is a world level object, so its hooks are dispatched by the
    // world's HUD pass rather than by an entity.

    StatusBarInit,
    StatusBarTick,
    StatusBarDraw,
    StatusBarScreenSizeChanged,
    StatusBarAttachToPlayer,
    StatusBarGetTop,
    StatusBarDrawCrosshair,

    // ── Frame hooks ─────────────────────────────────────────────────────────

    EventHandlerRenderUnderlay,
    EventHandlerRenderOverlay,

    // ── Player sprites ──────────────────────────────────────────────────────

    /// <summary><c>PlayerInfo.FindPSprite(layer)</c>.</summary>
    PlayerFindPSprite,

    Overlay,
    OverlayOffset,
    WeaponOffset,
    OverlayAlpha,
    OverlayScale,
    OverlayFlags,
    ClearOverlays,

    /// <summary><c>Actor.LineTrace</c>, which fills an <c>FLineTraceData</c>.</summary>
    LineTrace
}

public abstract class ZSharpMemberInfo
{
    public readonly string Name;
    public readonly ZSharpClassInfo DeclaringClass;
    public readonly ZSharpSpan Span;

    /// <summary>
    /// The identifier a backend emits for this member. Names are unique across
    /// the inheritance chain (they include the declaring class slot), so a
    /// subclass field or function can never hide an inherited one by accident.
    /// Native members leave this empty and are emitted from
    /// <see cref="ZSharpFieldInfo.Native"/> instead.
    /// </summary>
    public string CodegenName { get; internal set; } = string.Empty;

    /// <summary>
    /// The generated class a member belongs to, or empty for a native member.
    /// Cross object access uses it to name the behavior type it has to reach.
    /// </summary>
    public string CodegenOwner { get; internal set; } = string.Empty;

    protected ZSharpMemberInfo(string name, ZSharpClassInfo declaringClass, ZSharpSpan span)
    {
        Name = name;
        DeclaringClass = declaringClass;
        Span = span;
    }

    public abstract bool IsPrivateMember { get; }
    public abstract bool IsProtectedMember { get; }

    public override string ToString() => $"{DeclaringClass.Name}.{Name}";
}

public sealed class ZSharpFieldInfo : ZSharpMemberInfo
{
    public readonly ZSharpTypeInfo Type;
    public readonly bool IsStatic;
    public readonly bool IsReadOnly;
    public readonly bool IsPrivate;
    public readonly bool IsProtected;
    public readonly ZSharpExpression? Initializer;

    /// <summary>Storage slot inside the generated behavior class.</summary>
    public readonly int Slot;

    public readonly ZSharpNativeField Native;

    /// <summary>
    /// The CLR member a native member of a wrapper class (<c>Sector</c>, <c>Line</c>,
    /// <c>PlayerInfo</c>, …) maps to, or empty for every other field. A wrapper is a
    /// reference type that owns the implementation, so the generated code is an ordinary
    /// property read or write and needs no <see cref="ZNative"/> helper.
    /// </summary>
    public readonly string ClrMember;

    public ZSharpFieldInfo(string name, ZSharpClassInfo declaringClass, ZSharpTypeInfo type, bool isStatic,
        bool isReadOnly, bool isPrivate, bool isProtected, ZSharpExpression? initializer, int slot,
        ZSharpNativeField native, ZSharpSpan span, string clrMember = "") : base(name, declaringClass, span)
    {
        Type = type;
        IsStatic = isStatic;
        IsReadOnly = isReadOnly;
        IsPrivate = isPrivate;
        IsProtected = isProtected;
        Initializer = initializer;
        Slot = slot;
        Native = native;
        ClrMember = clrMember;
    }

    public bool IsNative => Native != ZSharpNativeField.None;

    public override bool IsPrivateMember => IsPrivate;
    public override bool IsProtectedMember => IsProtected;
}

public sealed class ZSharpParameterInfo
{
    public readonly string Name;
    public readonly ZSharpTypeInfo Type;
    public readonly ZSharpSpan Span;

    /// <summary>
    /// The value a call may leave out. Null means the argument is required.
    /// Only compile time constants are allowed, which is the same rule ZDoom
    /// applies, so a default never has to be evaluated at run time.
    /// </summary>
    public readonly ZSharpConstantValue? Default;

    /// <summary>
    /// True for the reference's <c>out</c> and <c>inout</c> parameters. Only an object type
    /// can be one here: the callee writes through the object, so the caller sees the result
    /// without the generated C# having to name the caller's storage. The binder refuses a
    /// value type for that reason, rather than copying and losing the write.
    /// </summary>
    public readonly bool IsOut;

    public ZSharpParameterInfo(string name, ZSharpTypeInfo type, ZSharpSpan span,
        ZSharpConstantValue? defaultValue = null, bool isOut = false)
    {
        Name = name;
        Type = type;
        Span = span;
        Default = defaultValue;
        IsOut = isOut;
    }
}

public sealed class ZSharpMethodInfo : ZSharpMemberInfo
{
    public readonly ZSharpTypeInfo ReturnType;
    public readonly IReadOnlyList<ZSharpParameterInfo> Parameters;
    public readonly bool IsStatic;
    public readonly bool IsVirtual;
    public readonly bool IsOverride;
    public readonly bool IsFinal;
    public readonly bool IsPrivate;
    public readonly bool IsProtected;
    public readonly ZSharpBlockStatement? Body;

    /// <summary>Method index inside the generated behavior class.</summary>
    public readonly int Slot;

    public readonly ZSharpNativeMethod Native;

    /// <summary>
    /// A DECORATE action function name, for the zero argument actions a script
    /// can call directly. Null for every other member.
    /// </summary>
    public readonly string? NativeAction;

    /// <summary>
    /// The CLR member a wrapper method maps to, or empty when the script name is the CLR
    /// name. It exists because ZScript member names are case insensitive while C# is not:
    /// <c>isSlope</c> is <c>IsSlope</c>.
    /// </summary>
    public readonly string ClrMember;

    /// <summary>
    /// True for a method of a wrapper class (<c>Sector</c>, <c>Line</c>,
    /// <c>LevelLocals</c>, …). The wrapper owns the implementation, so the generated
    /// code is an ordinary call on the target rather than a <see cref="ZNative"/> one.
    /// </summary>
    public readonly bool IsClrCall;

    public ZSharpMethodInfo(string name, ZSharpClassInfo declaringClass, ZSharpTypeInfo returnType,
        IReadOnlyList<ZSharpParameterInfo> parameters, bool isStatic, bool isVirtual, bool isOverride, bool isFinal,
        bool isPrivate, bool isProtected, ZSharpBlockStatement? body, int slot, ZSharpNativeMethod native,
        ZSharpSpan span, string? nativeAction = null, bool isClrCall = false, string clrMember = "")
        : base(name, declaringClass, span)
    {
        ReturnType = returnType;
        Parameters = parameters;
        IsStatic = isStatic;
        IsVirtual = isVirtual;
        IsOverride = isOverride;
        IsFinal = isFinal;
        IsPrivate = isPrivate;
        IsProtected = isProtected;
        Body = body;
        Slot = slot;
        Native = native;
        NativeAction = nativeAction;
        IsClrCall = isClrCall;
        ClrMember = clrMember;
    }

    public bool IsNative => Native != ZSharpNativeMethod.None || NativeAction != null || IsClrCall;

    /// <summary>A script function declared abstract has no body and is never emitted.</summary>
    public bool IsAbstract => Body == null && !IsNative;

    public override bool IsPrivateMember => IsPrivate;
    public override bool IsProtectedMember => IsProtected;

    /// <summary>
    /// True for the native virtuals the engine dispatches into a script class.
    /// These are emitted with the fixed override names rather than a generated
    /// method name.
    /// </summary>
    public bool IsEngineHook => Native is ZSharpNativeMethod.Tick or ZSharpNativeMethod.PostBeginPlay or
        ZSharpNativeMethod.Initialize or ZSharpNativeMethod.DoEffect or ZSharpNativeMethod.OnDestroy or
        ZSharpNativeMethod.EventHandlerRenderUnderlay or ZSharpNativeMethod.EventHandlerRenderOverlay or
        ZSharpNativeMethod.StatusBarInit or ZSharpNativeMethod.StatusBarTick or ZSharpNativeMethod.StatusBarDraw or
        ZSharpNativeMethod.StatusBarScreenSizeChanged or ZSharpNativeMethod.StatusBarAttachToPlayer or
        ZSharpNativeMethod.StatusBarGetTop or ZSharpNativeMethod.StatusBarDrawCrosshair;

    public bool MatchesSignature(ZSharpMethodInfo other)
    {
        if (!ReturnType.Equals(other.ReturnType) || Parameters.Count != other.Parameters.Count)
            return false;

        for (int i = 0; i < Parameters.Count; i++)
        {
            if (!Parameters[i].Type.Equals(other.Parameters[i].Type))
                return false;
        }

        return true;
    }
}

/// <summary>
/// What a script class is for. It decides which runtime base class the generated
/// type derives from and how the engine instantiates it, and it is inherited, so a
/// class that extends an event handler is an event handler.
/// </summary>
public enum ZSharpClassKind
{
    /// <summary>A DECORATE actor with a per entity behavior.</summary>
    Actor,

    /// <summary>A world level <c>EventHandler</c>: one instance per world, no entity.</summary>
    EventHandler,

    /// <summary>A <c>BaseStatusBar</c>: one instance per world, owns part of the HUD.</summary>
    StatusBar
}

/// <summary>
/// Which engine collection a wrapper class is a handle into. A class with a handle is
/// a <c>Sector</c>, <c>Line</c> or <c>Side</c>: it can be a script field, and the save
/// writes its index so the handle points at the same object after a load.
/// </summary>
public enum ZSharpHandleKind
{
    /// <summary>Not a geometry handle. A field of such a wrapper class cannot be saved.</summary>
    None,

    Sector,
    Line,
    Side
}

/// <summary>
/// A script class. Native classes (<c>Object</c> and <c>Actor</c>) are built
/// once by <see cref="ZSharpNativeClasses"/>; script classes are created per
/// compilation unit.
/// </summary>
public sealed class ZSharpClassInfo
{
    private readonly List<ZSharpFieldInfo> m_fields = [];
    private readonly List<ZSharpMethodInfo> m_methods = [];
    private readonly Dictionary<string, ZSharpFieldInfo> m_fieldsByName = new(System.StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ZSharpMethodInfo> m_methodsByName = new(System.StringComparer.OrdinalIgnoreCase);

    public readonly string Name;
    public readonly ZSharpSpan Span;
    public readonly bool IsNative;
    public readonly int ClassIndex;

    /// <summary>
    /// The CLR type generated code uses for a value of this class. Null means the
    /// entity handle type, which is what every actor class maps to; a non actor
    /// native class such as <c>WorldEvent</c> names its own runtime type.
    /// </summary>
    public readonly string? ClrName;

    public ZSharpClassInfo? BaseClass;

    /// <summary>
    /// What the class is for. A script class inherits its base class's kind, so a
    /// class extending an event handler is an event handler without any special
    /// case in the binder, the generator or the runtime registration.
    /// </summary>
    public ZSharpClassKind Kind = ZSharpClassKind.Actor;

    /// <summary>
    /// Which engine collection this class is a handle into, for the geometry classes.
    /// It decides whether a field of this type can be saved and how, and it is
    /// <see cref="ZSharpHandleKind.None"/> for every other class.
    /// </summary>
    public ZSharpHandleKind Handle = ZSharpHandleKind.None;

    /// <summary>
    /// True when the class is a native struct a script can declare as a variable, such as
    /// <c>FLineTraceData</c>. It is a CLR reference like every wrapper, but unlike a handle it
    /// exists on its own: declaring one constructs it, it is never null, and an <c>out</c>
    /// parameter of the type fills the caller's object.
    /// </summary>
    public bool IsValueStruct;

    /// <summary>
    /// False when the class cannot execute, for example because it declared a
    /// native method or extends a class that does not exist.
    /// </summary>
    public bool IsExecutable = true;

    /// <summary>
    /// True when the class declared <c>abstract</c>. An abstract world level object
    /// is never instantiated, because it exists only to be inherited from.
    /// </summary>
    public bool IsAbstract;

    /// <summary>The ZScript type for this class, created once on first use.</summary>
    public ZSharpTypeInfo Type { get; }

    public ZSharpClassInfo(string name, ZSharpSpan span, ZSharpClassInfo? baseClass, bool isNative, int classIndex,
        string? clrName = null)
    {
        Name = name;
        Span = span;
        BaseClass = baseClass;
        IsNative = isNative;
        ClassIndex = classIndex;
        ClrName = clrName;
        Type = ZSharpTypeInfo.ForClass(this);
    }

    public IReadOnlyList<ZSharpFieldInfo> Fields => m_fields;
    public IReadOnlyList<ZSharpMethodInfo> Methods => m_methods;

    public bool TryAddField(ZSharpFieldInfo field) => m_fieldsByName.TryAdd(field.Name, field) && Add(m_fields, field);

    public bool TryAddMethod(ZSharpMethodInfo method) => m_methodsByName.TryAdd(method.Name, method) && Add(m_methods, method);

    private static bool Add<T>(List<T> list, T item)
    {
        list.Add(item);
        return true;
    }

    public ZSharpFieldInfo? FindField(string name)
    {
        ZSharpClassInfo? current = this;
        while (current != null)
        {
            if (current.m_fieldsByName.TryGetValue(name, out ZSharpFieldInfo? field))
                return field;

            current = current.BaseClass;
        }

        return null;
    }

    public ZSharpMethodInfo? FindMethod(string name)
    {
        ZSharpClassInfo? current = this;
        while (current != null)
        {
            if (current.m_methodsByName.TryGetValue(name, out ZSharpMethodInfo? method))
                return method;

            current = current.BaseClass;
        }

        return null;
    }

    public ZSharpFieldInfo? FindOwnField(string name) =>
        m_fieldsByName.TryGetValue(name, out ZSharpFieldInfo? field) ? field : null;

    public ZSharpMethodInfo? FindOwnMethod(string name) =>
        m_methodsByName.TryGetValue(name, out ZSharpMethodInfo? method) ? method : null;

    public bool IsDescendantOf(ZSharpClassInfo candidate) => ZSharpConversions.IsAssignableToClass(this, candidate);

    public override string ToString() => Name;
}

/// <summary>A local variable or parameter of the method currently being bound.</summary>
public sealed class ZSharpLocalInfo
{
    public readonly string Name;
    public readonly ZSharpTypeInfo Type;
    public readonly bool IsParameter;
    public readonly int Slot;
    public readonly ZSharpSpan Span;

    /// <summary>
    /// The C# name, when it is not the slot derived one. Only the synthetic
    /// <c>invoker</c> of a state code block sets it, because the generated method
    /// declares that parameter by name and the body reaches it that way.
    /// </summary>
    public string CodegenName { get; internal set; } = string.Empty;

    public ZSharpLocalInfo(string name, ZSharpTypeInfo type, bool isParameter, int slot, ZSharpSpan span)
    {
        Name = name;
        Type = type;
        IsParameter = isParameter;
        Slot = slot;
        Span = span;
    }
}

/// <summary>Block scoped locals for one method body.</summary>
public sealed class ZSharpScope
{
    private readonly List<Dictionary<string, ZSharpLocalInfo>> m_frames = [new(System.StringComparer.OrdinalIgnoreCase)];
    private int m_nextSlot;

    public void Enter() => m_frames.Add(new Dictionary<string, ZSharpLocalInfo>(System.StringComparer.OrdinalIgnoreCase));

    public void Exit()
    {
        if (m_frames.Count > 1)
            m_frames.RemoveAt(m_frames.Count - 1);
    }

    public bool TryLookup(string name, out ZSharpLocalInfo? local)
    {
        for (int i = m_frames.Count - 1; i >= 0; i--)
        {
            if (m_frames[i].TryGetValue(name, out local))
                return true;
        }

        local = null;
        return false;
    }

    /// <summary>
    /// Declares a local in the innermost frame. Returns null when the name is
    /// already used in that frame, which the binder reports.
    /// </summary>
    public ZSharpLocalInfo? Declare(string name, ZSharpTypeInfo type, bool isParameter, ZSharpSpan span)
    {
        Dictionary<string, ZSharpLocalInfo> frame = m_frames[^1];
        if (frame.ContainsKey(name))
            return null;

        ZSharpLocalInfo local = new(name, type, isParameter, m_nextSlot++, span);
        frame[name] = local;
        return local;
    }

    /// <summary>Reserves a slot for a parameter without declaring it, used before the body is entered.</summary>
    public int ReserveSlot() => m_nextSlot++;
}
