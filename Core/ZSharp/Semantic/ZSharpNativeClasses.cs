using System;
using System.Collections.Generic;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// The native class model M1 exposes to scripts: <c>Object</c>, and an
/// <c>Actor</c> with the small set of members the engine can read or write
/// directly. M2 replaces this table with the tier 1 <c>Actor</c> standard
/// library; nothing outside this file needs to change for that.
/// </summary>
public static class ZSharpNativeClasses
{
    private static readonly Dictionary<string, ZSharpTypeInfo> PrimitiveTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ["void"] = ZSharpTypeInfo.Void,
        ["bool"] = ZSharpTypeInfo.Bool,
        ["int"] = ZSharpTypeInfo.Int,
        ["uint"] = ZSharpTypeInfo.Uint,
        ["float"] = ZSharpTypeInfo.Float,
        ["double"] = ZSharpTypeInfo.Double,
        ["string"] = ZSharpTypeInfo.String,
        ["name"] = ZSharpTypeInfo.Name,
        ["vector3"] = ZSharpTypeInfo.Vector3,
        ["vector2"] = ZSharpTypeInfo.Vector2,
        ["color"] = ZSharpTypeInfo.Color,
        ["textureid"] = ZSharpTypeInfo.TextureId,
        ["font"] = ZSharpTypeInfo.Font
    };

    public static ZSharpClassInfo Object { get; }
    public static ZSharpClassInfo Thinker { get; }
    public static ZSharpClassInfo Actor { get; }
    public static ZSharpClassInfo ThinkerIterator { get; }
    public static ZSharpClassInfo EventHandler { get; }
    public static ZSharpClassInfo WorldEvent { get; }
    public static ZSharpClassInfo BaseStatusBar { get; }
    public static ZSharpClassInfo PlayerInfo { get; }
    public static ZSharpClassInfo RenderEvent { get; }
    public static ZSharpClassInfo PSprite { get; }

    /// <summary>
    /// The weapon root. A script weapon class extends it, and it is the type
    /// <c>invoker</c> is cast to on a weapon sprite frame. Its members are the
    /// DECORATE weapon properties a script reads (see <see cref="AddWeaponMembers"/>);
    /// a script weapon's own fields are the generated class's.
    /// </summary>
    public static ZSharpClassInfo Weapon { get; }

    /// <summary>The type of <c>self</c> inside a script class.</summary>
    public static ZSharpTypeInfo ActorType => Actor.Type;

    static ZSharpNativeClasses()
    {
        Object = new ZSharpClassInfo("Object", ZSharpSpan.None, null, isNative: true, classIndex: 0);
        Thinker = new ZSharpClassInfo("Thinker", ZSharpSpan.None, Object, isNative: true, classIndex: 1);
        Actor = new ZSharpClassInfo("Actor", ZSharpSpan.None, Thinker, isNative: true, classIndex: 2);
        ThinkerIterator = new ZSharpClassInfo("ThinkerIterator", ZSharpSpan.None, Object, isNative: true,
            classIndex: 3, clrName: "ZThinkerIterator");
        EventHandler = new ZSharpClassInfo("EventHandler", ZSharpSpan.None, Object, isNative: true, classIndex: 4);
        EventHandler.Kind = ZSharpClassKind.EventHandler;
        WorldEvent = new ZSharpClassInfo("WorldEvent", ZSharpSpan.None, Object, isNative: true, classIndex: 5,
            clrName: "ZWorldEvent");
        BaseStatusBar = new ZSharpClassInfo("BaseStatusBar", ZSharpSpan.None, Object, isNative: true,
            classIndex: 6, clrName: "ZStatusBar");
        BaseStatusBar.Kind = ZSharpClassKind.StatusBar;
        PlayerInfo = new ZSharpClassInfo("PlayerInfo", ZSharpSpan.None, Object, isNative: true, classIndex: 7,
            clrName: "ZPlayerInfo");
        RenderEvent = new ZSharpClassInfo("RenderEvent", ZSharpSpan.None, Object, isNative: true, classIndex: 8,
            clrName: "ZRenderEvent");
        PSprite = new ZSharpClassInfo("PSprite", ZSharpSpan.None, Object, isNative: true, classIndex: 9,
            clrName: "ZPSprite");

        // A weapon is an actor in the reference, so its root sits under Actor. The
        // class exists so `invoker` and `is` can name it; a script weapon's own
        // fields live on its generated class, not here.
        Weapon = new ZSharpClassInfo("Weapon", ZSharpSpan.None, Actor, isNative: true, classIndex: 10);
        AddWeaponMembers();

        ThinkerIterator.TryAddMethod(new ZSharpMethodInfo("Create", ThinkerIterator, ThinkerIterator.Type,
            [new ZSharpParameterInfo("className", ZSharpTypeInfo.String, ZSharpSpan.None)], isStatic: true,
            isVirtual: false, isOverride: false, isFinal: false, isPrivate: false, isProtected: false, body: null,
            slot: -1, ZSharpNativeMethod.ThinkerIteratorCreate, ZSharpSpan.None));

        ThinkerIterator.TryAddMethod(new ZSharpMethodInfo("Next", ThinkerIterator, Thinker.Type, [], isStatic: false,
            isVirtual: false, isOverride: false, isFinal: false, isPrivate: false, isProtected: false, body: null,
            slot: -1, ZSharpNativeMethod.ThinkerIteratorNext, ZSharpSpan.None));

        AddField("health", ZSharpTypeInfo.Int, ZSharpNativeField.Health);
        AddField("pos", ZSharpTypeInfo.Vector3, ZSharpNativeField.Position, readOnly: true);
        AddField("angle", ZSharpTypeInfo.Double, ZSharpNativeField.Angle);
        AddField("vel", ZSharpTypeInfo.Vector3, ZSharpNativeField.Velocity);
        AddField("target", Actor.Type, ZSharpNativeField.Target);
        AddField("owner", Actor.Type, ZSharpNativeField.Owner);
        AddField("radius", ZSharpTypeInfo.Double, ZSharpNativeField.Radius);
        AddField("height", ZSharpTypeInfo.Double, ZSharpNativeField.Height);
        AddField("scale", ZSharpTypeInfo.Vector3, ZSharpNativeField.Scale);
        AddField("floorz", ZSharpTypeInfo.Double, ZSharpNativeField.FloorZ, readOnly: true);
        AddField("ceilingz", ZSharpTypeInfo.Double, ZSharpNativeField.CeilingZ, readOnly: true);
        AddField("bSolid", ZSharpTypeInfo.Bool, ZSharpNativeField.Solid);
        AddField("bShootable", ZSharpTypeInfo.Bool, ZSharpNativeField.Shootable);
        AddField("bInvisible", ZSharpTypeInfo.Bool, ZSharpNativeField.Invisible);
        AddField("bDropped", ZSharpTypeInfo.Bool, ZSharpNativeField.Dropped);
        AddField("bSpecial", ZSharpTypeInfo.Bool, ZSharpNativeField.Special);
        AddField("bIsMonster", ZSharpTypeInfo.Bool, ZSharpNativeField.IsMonster);

        // The player whose body this is. A weapon is an inventory item and has no
        // handle, so a mod reaches its own sprite layers through the pawn.
        AddField("player", PlayerInfo.Type, ZSharpNativeField.ActorPlayer, readOnly: true);

        AddMethod("Tick", ZSharpTypeInfo.Void, ZSharpNativeMethod.Tick, isVirtual: true);
        AddMethod("PostBeginPlay", ZSharpTypeInfo.Void, ZSharpNativeMethod.PostBeginPlay, isVirtual: true);
        AddMethod("Initialize", ZSharpTypeInfo.Void, ZSharpNativeMethod.Initialize, isVirtual: true);
        AddMethod("DoEffect", ZSharpTypeInfo.Void, ZSharpNativeMethod.DoEffect, isVirtual: true);
        AddMethod("OnDestroy", ZSharpTypeInfo.Void, ZSharpNativeMethod.OnDestroy, isVirtual: true);
        AddMethod("IsDead", ZSharpTypeInfo.Bool, ZSharpNativeMethod.IsDead, isVirtual: false);

        List<ZSharpParameterInfo> logParameters = [new("message", ZSharpTypeInfo.String, ZSharpSpan.None)];
        Actor.TryAddMethod(new ZSharpMethodInfo("A_Log", Actor, ZSharpTypeInfo.Void, logParameters, isStatic: false,
            isVirtual: false, isOverride: false, isFinal: false, isPrivate: false, isProtected: false, body: null,
            slot: -1, ZSharpNativeMethod.ALog, ZSharpSpan.None));

        // The rest of the action surface is the table of actions that have a real
        // implementation, so it cannot drift from the engine.
        ZSharpActionLibrary.AddTo(Actor);

        // Every level-scoped hook except WorldTick takes the event struct. The
        // names and arities follow the reference port's events.zs, so a mod that
        // overrides them matches without adjustments.
        List<ZSharpParameterInfo> worldEvent = [new ZSharpParameterInfo("e", WorldEvent.Type, ZSharpSpan.None)];

        AddEventHandlerMethod("WorldLoaded", worldEvent, ZSharpNativeMethod.None);
        AddEventHandlerMethod("WorldUnloaded", worldEvent, ZSharpNativeMethod.None);
        AddEventHandlerMethod("WorldTick", [], ZSharpNativeMethod.None);
        AddEventHandlerMethod("WorldThingSpawned", worldEvent, ZSharpNativeMethod.None);
        AddEventHandlerMethod("WorldThingDestroyed", worldEvent, ZSharpNativeMethod.None);
        AddEventHandlerMethod("WorldThingDied", worldEvent, ZSharpNativeMethod.None);

        // The two frame hooks get the camera state, so an overlay can place
        // something in the view's direction.
        List<ZSharpParameterInfo> renderEvent = [new ZSharpParameterInfo("e", RenderEvent.Type, ZSharpSpan.None)];

        EventHandler.TryAddMethod(new ZSharpMethodInfo("RenderUnderlay", EventHandler, ZSharpTypeInfo.Void,
            renderEvent, isStatic: false, isVirtual: true, isOverride: false, isFinal: false, isPrivate: false,
            isProtected: false, body: null, slot: -1, ZSharpNativeMethod.EventHandlerRenderUnderlay,
            ZSharpSpan.None));

        EventHandler.TryAddMethod(new ZSharpMethodInfo("RenderOverlay", EventHandler, ZSharpTypeInfo.Void,
            renderEvent, isStatic: false, isVirtual: true, isOverride: false, isFinal: false, isPrivate: false,
            isProtected: false, body: null, slot: -1, ZSharpNativeMethod.EventHandlerRenderOverlay,
            ZSharpSpan.None));

        WorldEvent.TryAddField(new ZSharpFieldInfo("thing", WorldEvent, Actor.Type, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.WorldEventThing, ZSharpSpan.None));

        WorldEvent.TryAddField(new ZSharpFieldInfo("issavegame", WorldEvent, ZSharpTypeInfo.Bool, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.WorldEventIsSaveGame, ZSharpSpan.None));

        WorldEvent.TryAddField(new ZSharpFieldInfo("isreopen", WorldEvent, ZSharpTypeInfo.Bool, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.WorldEventIsReopen, ZSharpSpan.None));

        AddStatusBarHooks();
        AddPlayerInfoMembers();
        AddRenderEventMembers();
        AddPSpriteMembers();
    }

    /// <summary>
    /// The DECORATE weapon properties a script reads. A weapon class has no members of
    /// its own here: its fields are the generated class's, and these are the values the
    /// definition was built with. They are read only, because one property belongs to
    /// every instance of the class.
    /// </summary>
    private static void AddWeaponMembers()
    {
        AddWeaponField("AmmoType1", ZSharpTypeInfo.Name, ZSharpNativeField.WeaponAmmoType1);
        AddWeaponField("AmmoType2", ZSharpTypeInfo.Name, ZSharpNativeField.WeaponAmmoType2);
        AddWeaponField("AmmoUse1", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponAmmoUse1);
        AddWeaponField("AmmoUse2", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponAmmoUse2);
        AddWeaponField("AmmoGive1", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponAmmoGive1);
        AddWeaponField("AmmoGive2", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponAmmoGive2);
        AddWeaponField("MinSelAmmo1", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponMinSelAmmo1);
        AddWeaponField("MinSelAmmo2", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponMinSelAmmo2);
        AddWeaponField("Kickback", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponKickBack);
        AddWeaponField("BobSpeed", ZSharpTypeInfo.Float, ZSharpNativeField.WeaponBobSpeed);
        AddWeaponField("BobRangeX", ZSharpTypeInfo.Float, ZSharpNativeField.WeaponBobRangeX);
        AddWeaponField("BobRangeY", ZSharpTypeInfo.Float, ZSharpNativeField.WeaponBobRangeY);
        AddWeaponField("ReadySound", ZSharpTypeInfo.Name, ZSharpNativeField.WeaponReadySound);
        AddWeaponField("UpSound", ZSharpTypeInfo.Name, ZSharpNativeField.WeaponUpSound);
        AddWeaponField("SelectionOrder", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponSelectionOrder);
        AddWeaponField("SlotNumber", ZSharpTypeInfo.Int, ZSharpNativeField.WeaponSlotNumber);
        AddWeaponField("SisterWeapon", Weapon.Type, ZSharpNativeField.WeaponSisterWeapon);
    }

    private static void AddWeaponField(string name, ZSharpTypeInfo type, ZSharpNativeField native)
    {
        Weapon.TryAddField(new ZSharpFieldInfo(name, Weapon, type, isStatic: false, isReadOnly: true,
            isPrivate: false, isProtected: false, initializer: null, slot: -1, native, ZSharpSpan.None));
    }

    /// <summary>
    /// The members of a player sprite layer a script reads or writes. Only the ones this
    /// engine honours are here: <c>CurState</c>, <c>baseScale</c>, the pivot, rotation
    /// and vertex offset fields are not modelled, and a mod that uses them gets an
    /// unknown member rather than a silent zero.
    /// </summary>
    private static void AddPSpriteMembers()
    {
        AddPSpriteField("ID", ZSharpTypeInfo.Int, ZSharpNativeField.PSpriteId, readOnly: true);
        AddPSpriteField("Owner", PlayerInfo.Type, ZSharpNativeField.PSpriteOwner, readOnly: true);
        AddPSpriteField("Caller", Actor.Type, ZSharpNativeField.PSpriteCaller, readOnly: true);
        AddPSpriteField("X", ZSharpTypeInfo.Double, ZSharpNativeField.PSpriteX);
        AddPSpriteField("Y", ZSharpTypeInfo.Double, ZSharpNativeField.PSpriteY);
        AddPSpriteField("Alpha", ZSharpTypeInfo.Double, ZSharpNativeField.PSpriteAlpha);
        AddPSpriteField("Scale", ZSharpTypeInfo.Vector2, ZSharpNativeField.PSpriteScale);
        AddPSpriteField("Tics", ZSharpTypeInfo.Int, ZSharpNativeField.PSpriteTics);
        AddPSpriteField("Sprite", ZSharpTypeInfo.Name, ZSharpNativeField.PSpriteSprite, readOnly: true);
        AddPSpriteField("Frame", ZSharpTypeInfo.Int, ZSharpNativeField.PSpriteFrame, readOnly: true);
    }

    private static void AddPSpriteField(string name, ZSharpTypeInfo type, ZSharpNativeField native,
        bool readOnly = false)
    {
        PSprite.TryAddField(new ZSharpFieldInfo(name, PSprite, type, isStatic: false, isReadOnly: readOnly,
            isPrivate: false, isProtected: false, initializer: null, slot: -1, native, ZSharpSpan.None));
    }

    /// <summary>
    /// The <c>BaseStatusBar</c> hooks a script overrides, with the reference's
    /// signatures. The state values are <c>EHudState</c>: 0 is the normal bar and 1
    /// the fullscreen HUD.
    /// </summary>
    private static void AddStatusBarHooks()
    {
        AddStatusBarHook("Init", [], ZSharpTypeInfo.Void, ZSharpNativeMethod.StatusBarInit);
        AddStatusBarHook("Tick", [], ZSharpTypeInfo.Void, ZSharpNativeMethod.StatusBarTick);
        AddStatusBarHook("ScreenSizeChanged", [], ZSharpTypeInfo.Void, ZSharpNativeMethod.StatusBarScreenSizeChanged);
        AddStatusBarHook("Draw", [new ZSharpParameterInfo("state", ZSharpTypeInfo.Int, ZSharpSpan.None),
            new ZSharpParameterInfo("TicFrac", ZSharpTypeInfo.Double, ZSharpSpan.None)], ZSharpTypeInfo.Void,
            ZSharpNativeMethod.StatusBarDraw);
        AddStatusBarHook("AttachToPlayer", [new ZSharpParameterInfo("player", PlayerInfo.Type, ZSharpSpan.None)],
            ZSharpTypeInfo.Void, ZSharpNativeMethod.StatusBarAttachToPlayer);
        AddStatusBarHook("GetTopOfStatusBar", [], ZSharpTypeInfo.Int, ZSharpNativeMethod.StatusBarGetTop);
        AddStatusBarHook("DrawCrosshair", [new ZSharpParameterInfo("TicFrac", ZSharpTypeInfo.Double, ZSharpSpan.None)],
            ZSharpTypeInfo.Void, ZSharpNativeMethod.StatusBarDrawCrosshair);

        // The player the bar draws for. The engine assigns it in AttachToPlayer, so a
        // script may read it but not write it.
        BaseStatusBar.TryAddField(new ZSharpFieldInfo("CPlayer", BaseStatusBar, PlayerInfo.Type, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.StatusBarCPlayer, ZSharpSpan.None));
    }

    private static void AddStatusBarHook(string name, List<ZSharpParameterInfo> parameters, ZSharpTypeInfo returnType,
        ZSharpNativeMethod native)
    {
        BaseStatusBar.TryAddMethod(new ZSharpMethodInfo(name, BaseStatusBar, returnType, parameters,
            isStatic: false, isVirtual: true, isOverride: false, isFinal: false, isPrivate: false,
            isProtected: false, body: null, slot: -1, native, ZSharpSpan.None));
    }

    private static void AddPlayerInfoMembers()
    {        PlayerInfo.TryAddField(new ZSharpFieldInfo("mo", PlayerInfo, Actor.Type, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.PlayerInfoMo, ZSharpSpan.None));

        PlayerInfo.TryAddField(new ZSharpFieldInfo("health", PlayerInfo, ZSharpTypeInfo.Int, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.PlayerInfoHealth, ZSharpSpan.None));

        PlayerInfo.TryAddField(new ZSharpFieldInfo("armor", PlayerInfo, ZSharpTypeInfo.Int, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.PlayerInfoArmor, ZSharpSpan.None));

        List<ZSharpParameterInfo> findPSprite =
            [new ZSharpParameterInfo("layer", ZSharpTypeInfo.Int, ZSharpSpan.None)];

        PlayerInfo.TryAddMethod(new ZSharpMethodInfo("FindPSprite", PlayerInfo, PSprite.Type, findPSprite,
            isStatic: false, isVirtual: false, isOverride: false, isFinal: false, isPrivate: false,
            isProtected: false, body: null, slot: -1, ZSharpNativeMethod.PlayerFindPSprite, ZSharpSpan.None));
    }

    /// <summary>
    /// The <c>RenderEvent</c> a <c>RenderOverlay</c> hook receives: where the view
    /// is and how far the frame is between two tics.
    /// </summary>
    private static void AddRenderEventMembers()
    {
        AddRenderEventField("ViewPos", ZSharpTypeInfo.Vector3, ZSharpNativeField.RenderEventViewPos);
        AddRenderEventField("ViewAngle", ZSharpTypeInfo.Double, ZSharpNativeField.RenderEventViewAngle);
        AddRenderEventField("ViewPitch", ZSharpTypeInfo.Double, ZSharpNativeField.RenderEventViewPitch);
        AddRenderEventField("ViewRoll", ZSharpTypeInfo.Double, ZSharpNativeField.RenderEventViewRoll);
        AddRenderEventField("FracTic", ZSharpTypeInfo.Double, ZSharpNativeField.RenderEventFracTic);
        AddRenderEventField("Camera", Actor.Type, ZSharpNativeField.RenderEventCamera);
    }

    private static void AddRenderEventField(string name, ZSharpTypeInfo type, ZSharpNativeField native)
    {
        RenderEvent.TryAddField(new ZSharpFieldInfo(name, RenderEvent, type, isStatic: false, isReadOnly: true,
            isPrivate: false, isProtected: false, initializer: null, slot: -1, native, ZSharpSpan.None));
    }

    private static void AddEventHandlerMethod(string name, List<ZSharpParameterInfo> parameters,
        ZSharpNativeMethod native)
    {
        EventHandler.TryAddMethod(new ZSharpMethodInfo(name, EventHandler, ZSharpTypeInfo.Void, parameters,
            isStatic: false, isVirtual: true, isOverride: false, isFinal: false, isPrivate: false,
            isProtected: false, body: null, slot: -1, native, ZSharpSpan.None));
    }

    private static void AddField(string name, ZSharpTypeInfo type, ZSharpNativeField native, bool readOnly = false)
    {
        Actor.TryAddField(new ZSharpFieldInfo(name, Actor, type, isStatic: false, isReadOnly: readOnly,
            isPrivate: false, isProtected: false, initializer: null, slot: -1, native, ZSharpSpan.None));
    }

    private static void AddMethod(string name, ZSharpTypeInfo returnType, ZSharpNativeMethod native, bool isVirtual)
    {
        Actor.TryAddMethod(new ZSharpMethodInfo(name, Actor, returnType, [], isStatic: false, isVirtual, isOverride: false,
            isFinal: false, isPrivate: false, isProtected: false, body: null, slot: -1, native, ZSharpSpan.None));
    }

    /// <summary>
    /// Resolves a primitive type name, or the native class names <c>Object</c>
    /// and <c>Actor</c>. Returns null for anything else so the caller can report
    /// an unknown type.
    /// </summary>
    public static ZSharpTypeInfo? Resolve(string name)
    {
        if (PrimitiveTypes.TryGetValue(name, out ZSharpTypeInfo? type))
            return type;

        if (name.Equals("Object", StringComparison.OrdinalIgnoreCase))
            return Object.Type;

        if (name.Equals("Thinker", StringComparison.OrdinalIgnoreCase))
            return Thinker.Type;

        if (name.Equals("Actor", StringComparison.OrdinalIgnoreCase))
            return Actor.Type;

        if (name.Equals("ThinkerIterator", StringComparison.OrdinalIgnoreCase))
            return ThinkerIterator.Type;

        if (name.Equals("EventHandler", StringComparison.OrdinalIgnoreCase))
            return EventHandler.Type;

        if (name.Equals("WorldEvent", StringComparison.OrdinalIgnoreCase))
            return WorldEvent.Type;

        if (name.Equals("BaseStatusBar", StringComparison.OrdinalIgnoreCase))
            return BaseStatusBar.Type;

        if (name.Equals("PlayerInfo", StringComparison.OrdinalIgnoreCase))
            return PlayerInfo.Type;

        if (name.Equals("RenderEvent", StringComparison.OrdinalIgnoreCase))
            return RenderEvent.Type;

        if (name.Equals("PSprite", StringComparison.OrdinalIgnoreCase))
            return PSprite.Type;

        if (name.Equals("Weapon", StringComparison.OrdinalIgnoreCase))
            return Weapon.Type;

        return null;
    }

    /// <summary>True for the class names that are always available to a script.</summary>
    public static bool IsNativeClassName(string name) =>
        name.Equals("Object", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Thinker", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Actor", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("ThinkerIterator", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("EventHandler", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("WorldEvent", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("BaseStatusBar", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("PlayerInfo", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("RenderEvent", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("PSprite", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Weapon", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when <paramref name="info"/> owns the HUD rather than an entity. A
    /// status bar has no entity, one instance per world, and no save state.
    /// </summary>
    public static bool IsStatusBarClass(ZSharpClassInfo info) => info.Kind == ZSharpClassKind.StatusBar;

    /// <summary>True when a declared parent name means "status bar".</summary>
    public static bool IsStatusBarParent(string? parent) =>
        parent != null && parent.Equals("BaseStatusBar", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when <paramref name="info"/> is a world event handler rather than an
    /// actor. The kind is inherited, so this is a field read, not a walk.
    /// </summary>
    public static bool IsEventHandlerClass(ZSharpClassInfo info) => info.Kind == ZSharpClassKind.EventHandler;

    /// <summary>True when a declared parent name means "world event handler".</summary>
    public static bool IsEventHandlerParent(string? parent) =>
        parent != null && parent.Equals("EventHandler", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when a declared parent name is the weapon root. A weapon is an actor,
    /// so this only decides which native class the type name resolves to.
    /// </summary>
    public static bool IsWeaponParent(string? parent) =>
        parent != null && parent.Equals("Weapon", StringComparison.OrdinalIgnoreCase);
}
