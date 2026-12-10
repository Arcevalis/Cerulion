using System;
using System.Collections.Generic;
using Cerulion.ZSharp.Ast;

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

    /// <summary>
    /// The <c>Level</c> object. It is a wrapper class, not an actor: its members read
    /// the world through the CLR type, and it carries no entity.
    /// </summary>
    public static ZSharpClassInfo LevelLocals { get; }

    /// <summary>A handle to one of the world's sectors.</summary>
    public static ZSharpClassInfo Sector { get; }

    /// <summary>A handle to one of the world's lines.</summary>
    public static ZSharpClassInfo Line { get; }

    /// <summary>A handle to one of the world's sidedefs.</summary>
    public static ZSharpClassInfo Side { get; }

    /// <summary>A sector's floor or ceiling plane, which a sector handle hands out.</summary>
    public static ZSharpClassInfo SecPlane { get; }

    /// <summary>The iterator <c>Level.CreateSectorTagIterator</c> returns.</summary>
    public static ZSharpClassInfo SectorTagIterator { get; }

    /// <summary>
    /// <c>FLineTraceData</c>, what <c>Actor.LineTrace</c> reports. The reference declares it
    /// as a struct and hands it out through an <c>out</c> parameter; here it is a wrapper
    /// class with a CLR type of its own, because a script variable of it has to exist before
    /// the engine can fill it.
    /// </summary>
    public static ZSharpClassInfo LineTraceData { get; }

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

        // The level and its geometry. They are wrapper classes: a CLR reference whose
        // members are the engine's own state, so a read cannot drift from what the
        // renderer and the save use.
        Sector = new ZSharpClassInfo("Sector", ZSharpSpan.None, Object, isNative: true, classIndex: 12,
            clrName: "ZSector");
        Sector.Handle = ZSharpHandleKind.Sector;

        Line = new ZSharpClassInfo("Line", ZSharpSpan.None, Object, isNative: true, classIndex: 13,
            clrName: "ZLine");
        Line.Handle = ZSharpHandleKind.Line;

        Side = new ZSharpClassInfo("Side", ZSharpSpan.None, Object, isNative: true, classIndex: 14,
            clrName: "ZSide");
        Side.Handle = ZSharpHandleKind.Side;

        SecPlane = new ZSharpClassInfo("SecPlane", ZSharpSpan.None, Object, isNative: true, classIndex: 15,
            clrName: "ZSecPlane");

        SectorTagIterator = new ZSharpClassInfo("SectorTagIterator", ZSharpSpan.None, Object, isNative: true,
            classIndex: 16, clrName: "ZSectorTagIterator");

        LineTraceData = new ZSharpClassInfo("FLineTraceData", ZSharpSpan.None, Object, isNative: true,
            classIndex: 17, clrName: "ZLineTraceData");
        LineTraceData.IsValueStruct = true;

        LevelLocals = new ZSharpClassInfo("LevelLocals", ZSharpSpan.None, Object, isNative: true,
            classIndex: 11, clrName: "ZLevelLocals");

        AddSectorMembers();
        AddLineMembers();
        AddSideMembers();
        AddSecPlaneMembers();
        AddSectorTagIteratorMembers();
        AddLevelLocalsMembers();
        AddLineTraceDataMembers();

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

        // The reference's ray cast: the result goes into an out parameter, which is null when
        // the caller only wants to know whether something is there. Every argument after pitch
        // has a default, as the reference declares it.
        List<ZSharpParameterInfo> traceParameters =
        [
            Parameter("angle", ZSharpTypeInfo.Double),
            Parameter("distance", ZSharpTypeInfo.Double),
            Parameter("pitch", ZSharpTypeInfo.Double),
            OptionalParameter("flags", ZSharpTypeInfo.Int, 0),
            OptionalParameter("offsetz", ZSharpTypeInfo.Double, 0.0),
            OptionalParameter("offsetforward", ZSharpTypeInfo.Double, 0.0),
            OptionalParameter("offsetside", ZSharpTypeInfo.Double, 0.0),
            OptionalOutParameter("data", LineTraceData.Type)
        ];
        Actor.TryAddMethod(new ZSharpMethodInfo("LineTrace", Actor, ZSharpTypeInfo.Bool, traceParameters,
            isStatic: false, isVirtual: false, isOverride: false, isFinal: false, isPrivate: false,
            isProtected: false, body: null, slot: -1, ZSharpNativeMethod.LineTrace, ZSharpSpan.None));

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

    // ── Level and geometry ──────────────────────────────────────────────────────
    // These classes are CLR references whose members are the engine's own state. A
    // member is declared once here and implemented once in the wrapper, so the surface
    // cannot drift from what the engine reads or writes.

    /// <summary>
    /// One read only member of a wrapper class, matched to the CLR member that owns it.
    /// <paramref name="clrMember"/> carries the CLR spelling, which is where
    /// <c>lightlevel</c> becomes <c>LightLevel</c>.
    /// </summary>
    private static void AddWrapperField(ZSharpClassInfo owner, string name, ZSharpTypeInfo type, string clrMember,
        bool readOnly = true)
    {
        owner.TryAddField(new ZSharpFieldInfo(name, owner, type, isStatic: false, isReadOnly: readOnly,
            isPrivate: false, isProtected: false, initializer: null, slot: -1, ZSharpNativeField.None,
            ZSharpSpan.None, clrMember));
    }

    /// <summary>
    /// One function of a wrapper class. The wrapper owns the implementation, so the
    /// emitted call is an ordinary one on the target.
    /// </summary>
    private static void AddWrapperMethod(ZSharpClassInfo owner, string name, ZSharpTypeInfo returnType,
        IReadOnlyList<ZSharpParameterInfo> parameters, string clrMember = "")
    {
        owner.TryAddMethod(new ZSharpMethodInfo(name, owner, returnType, parameters, isStatic: false,
            isVirtual: false, isOverride: false, isFinal: false, isPrivate: false, isProtected: false,
            body: null, slot: -1, ZSharpNativeMethod.None, ZSharpSpan.None, nativeAction: null, isClrCall: true,
            clrMember: clrMember));
    }

    private static ZSharpParameterInfo Parameter(string name, ZSharpTypeInfo type) =>
        new(name, type, ZSharpSpan.None);

    private static ZSharpParameterInfo OptionalParameter(string name, ZSharpTypeInfo type, bool defaultValue) =>
        new(name, type, ZSharpSpan.None, ZSharpConstantValue.FromBoolean(defaultValue));

    private static ZSharpParameterInfo OptionalParameter(string name, ZSharpTypeInfo type, long defaultValue) =>
        new(name, type, ZSharpSpan.None, ZSharpConstantValue.FromInteger(defaultValue));

    private static ZSharpParameterInfo OptionalParameter(string name, ZSharpTypeInfo type, double defaultValue) =>
        new(name, type, ZSharpSpan.None, ZSharpConstantValue.FromDouble(defaultValue));

    /// <summary>
    /// A parameter the reference declares <c>out</c> with a <c>null</c> default, so a call may
    /// leave it out entirely. The object is shared with the callee, which is what makes the
    /// result reach the caller.
    /// </summary>
    private static ZSharpParameterInfo OptionalOutParameter(string name, ZSharpTypeInfo type) =>
        new(name, type, ZSharpSpan.None, ZSharpConstantValue.FromNull(), isOut: true);

    /// <summary>
    /// The members of <c>FLineTraceData</c>. They describe one trace's result, so they are
    /// read only: a write would change what the script reads back and nothing else, which is
    /// the same rule the other engine-filled wrappers follow.
    /// </summary>
    private static void AddLineTraceDataMembers()
    {
        AddWrapperField(LineTraceData, "HitType", ZSharpTypeInfo.Int, "HitType");
        AddWrapperField(LineTraceData, "HitActor", Actor.Type, "HitActor");
        AddWrapperField(LineTraceData, "HitLine", Line.Type, "HitLine");
        AddWrapperField(LineTraceData, "HitSector", Sector.Type, "HitSector");
        AddWrapperField(LineTraceData, "HitTexture", ZSharpTypeInfo.TextureId, "HitTexture");
        AddWrapperField(LineTraceData, "HitLocation", ZSharpTypeInfo.Vector3, "HitLocation");
        AddWrapperField(LineTraceData, "HitDir", ZSharpTypeInfo.Vector3, "HitDir");
        AddWrapperField(LineTraceData, "Distance", ZSharpTypeInfo.Double, "Distance");
        AddWrapperField(LineTraceData, "NumPortals", ZSharpTypeInfo.Int, "NumPortals");
        AddWrapperField(LineTraceData, "LineSide", ZSharpTypeInfo.Int, "LineSide");
        AddWrapperField(LineTraceData, "LinePart", ZSharpTypeInfo.Int, "LinePart");
        AddWrapperField(LineTraceData, "SectorPlane", ZSharpTypeInfo.Int, "SectorPlane");
    }

    /// <summary>
    /// The value members of <c>Sector</c>. The members the reference declares as plain
    /// writable fields are writable here, and each write goes through the engine setter
    /// that reconciles it, so the renderer and the save see it. Everything the reference
    /// has no engine value for stays read only (see the comment on <c>special</c>).
    /// </summary>
    private static void AddSectorMembers()
    {
        AddWrapperField(Sector, "sectornum", ZSharpTypeInfo.Int, "Sectornum");
        AddWrapperField(Sector, "lightlevel", ZSharpTypeInfo.Int, "LightLevel", readOnly: false);

        // The reference's `special` is a writable field, but this engine's is a translated
        // enumerated type whose behaviour is set up at map load, so a write would change
        // the number without applying the effect. It stays read only rather than lying.
        AddWrapperField(Sector, "special", ZSharpTypeInfo.Int, "Special");
        AddWrapperField(Sector, "friction", ZSharpTypeInfo.Double, "Friction", readOnly: false);
        AddWrapperField(Sector, "gravity", ZSharpTypeInfo.Double, "Gravity", readOnly: false);
        AddWrapperField(Sector, "floorplane", SecPlane.Type, "FloorPlane");
        AddWrapperField(Sector, "ceilingplane", SecPlane.Type, "CeilingPlane");
        AddWrapperField(Sector, "lines", ZSharpTypeInfo.ForArray(Line.Type), "Lines");

        AddWrapperMethod(Sector, "Index", ZSharpTypeInfo.Int, []);
        AddWrapperMethod(Sector, "CenterFloor", ZSharpTypeInfo.Double, []);
        AddWrapperMethod(Sector, "CenterCeiling", ZSharpTypeInfo.Double, []);
        AddWrapperMethod(Sector, "CountTags", ZSharpTypeInfo.Int, []);
        AddWrapperMethod(Sector, "GetTag", ZSharpTypeInfo.Int, [Parameter("index", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "GetTexture", ZSharpTypeInfo.TextureId, [Parameter("position", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "GetLightLevel", ZSharpTypeInfo.Int, []);
        AddWrapperMethod(Sector, "GetXOffset", ZSharpTypeInfo.Double, [Parameter("position", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "GetYOffset", ZSharpTypeInfo.Double, [Parameter("position", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "GetXScale", ZSharpTypeInfo.Double, [Parameter("position", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "GetYScale", ZSharpTypeInfo.Double, [Parameter("position", ZSharpTypeInfo.Int)]);

        AddWrapperMethod(Sector, "SetTexture", ZSharpTypeInfo.Void, [Parameter("position", ZSharpTypeInfo.Int),
            Parameter("tex", ZSharpTypeInfo.TextureId)]);
        AddWrapperMethod(Sector, "SetLightLevel", ZSharpTypeInfo.Void, [Parameter("newval", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "ChangeLightLevel", ZSharpTypeInfo.Void, [Parameter("newval", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "GetPlaneLight", ZSharpTypeInfo.Int, [Parameter("pos", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "SetPlaneLight", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("level", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Sector, "SetXOffset", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("offset", ZSharpTypeInfo.Double)]);
        AddWrapperMethod(Sector, "AddXOffset", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("offset", ZSharpTypeInfo.Double)]);
        AddWrapperMethod(Sector, "SetYOffset", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("offset", ZSharpTypeInfo.Double)]);
        AddWrapperMethod(Sector, "AddYOffset", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("offset", ZSharpTypeInfo.Double)]);
        AddWrapperMethod(Sector, "SetXScale", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("scale", ZSharpTypeInfo.Double)]);
        AddWrapperMethod(Sector, "SetYScale", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("scale", ZSharpTypeInfo.Double)]);
        AddWrapperMethod(Sector, "SetAngle", ZSharpTypeInfo.Void, [Parameter("pos", ZSharpTypeInfo.Int),
            Parameter("angle", ZSharpTypeInfo.Double)]);
        AddWrapperMethod(Sector, "SetFade", ZSharpTypeInfo.Void, [Parameter("color", ZSharpTypeInfo.Color)]);
        AddWrapperMethod(Sector, "SetFogDensity", ZSharpTypeInfo.Void, [Parameter("dens", ZSharpTypeInfo.Int)]);

        // One step of a plane move, with the reference's destination (a plane distance, not
        // a height) and its EMoveResult.
        List<ZSharpParameterInfo> moveFloor =
        [
            Parameter("speed", ZSharpTypeInfo.Double), Parameter("dest", ZSharpTypeInfo.Double),
            Parameter("crush", ZSharpTypeInfo.Int), Parameter("direction", ZSharpTypeInfo.Int),
            Parameter("hexencrush", ZSharpTypeInfo.Bool),
            OptionalParameter("instant", ZSharpTypeInfo.Bool, false)
        ];
        AddWrapperMethod(Sector, "MoveFloor", ZSharpTypeInfo.Int, moveFloor);

        AddWrapperMethod(Sector, "MoveCeiling", ZSharpTypeInfo.Int, [Parameter("speed", ZSharpTypeInfo.Double),
            Parameter("dest", ZSharpTypeInfo.Double), Parameter("crush", ZSharpTypeInfo.Int),
            Parameter("direction", ZSharpTypeInfo.Int), Parameter("hexencrush", ZSharpTypeInfo.Bool)]);
    }

    /// <summary>
    /// The members of <c>Line</c>. <c>special</c> and the elements of <c>args</c> are
    /// writable; the array itself is not, because a script must not replace the line's
    /// argument block with one of its own.
    /// </summary>
    private static void AddLineMembers()
    {
        AddWrapperField(Line, "v1", ZSharpTypeInfo.Vector2, "V1");
        AddWrapperField(Line, "v2", ZSharpTypeInfo.Vector2, "V2");
        AddWrapperField(Line, "delta", ZSharpTypeInfo.Vector2, "Delta");
        AddWrapperField(Line, "special", ZSharpTypeInfo.Int, "Special", readOnly: false);
        AddWrapperField(Line, "alpha", ZSharpTypeInfo.Double, "Alpha");
        AddWrapperField(Line, "frontsector", Sector.Type, "FrontSector");
        AddWrapperField(Line, "backsector", Sector.Type, "BackSector");
        AddWrapperField(Line, "sidedef", ZSharpTypeInfo.ForArray(Side.Type), "Sidedef");
        AddWrapperField(Line, "args", ZSharpTypeInfo.ForArray(ZSharpTypeInfo.Int), "Args");

        AddWrapperMethod(Line, "Index", ZSharpTypeInfo.Int, []);
        AddWrapperMethod(Line, "GetHealth", ZSharpTypeInfo.Int, []);
        AddWrapperMethod(Line, "GetHealthGroup", ZSharpTypeInfo.Int, []);
        AddWrapperMethod(Line, "SetHealth", ZSharpTypeInfo.Void, [Parameter("newhealth", ZSharpTypeInfo.Int)]);

        // The reference's Activate: the side picks front or back and the type is the SPAC
        // activation mask, which decides which activation the line has to allow.
        AddWrapperMethod(Line, "Activate", ZSharpTypeInfo.Bool, [Parameter("activator", Actor.Type),
            Parameter("side", ZSharpTypeInfo.Int), Parameter("type", ZSharpTypeInfo.Int)]);
    }

    /// <summary>
    /// The members of <c>Side</c>. Only the textures are writable: the wall light and the
    /// side's offsets are baked into the static geometry with no invalidation event, so a
    /// write would not be drawn and is refused instead.
    /// </summary>
    private static void AddSideMembers()
    {
        AddWrapperField(Side, "sector", Sector.Type, "Sector");
        AddWrapperField(Side, "linedef", Line.Type, "Linedef");
        AddWrapperField(Side, "Light", ZSharpTypeInfo.Int, "Light");

        AddWrapperMethod(Side, "Index", ZSharpTypeInfo.Int, []);
        AddWrapperMethod(Side, "GetTexture", ZSharpTypeInfo.TextureId, [Parameter("which", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Side, "SetTexture", ZSharpTypeInfo.Void, [Parameter("which", ZSharpTypeInfo.Int),
            Parameter("tex", ZSharpTypeInfo.TextureId)]);
        AddWrapperMethod(Side, "GetTextureXOffset", ZSharpTypeInfo.Double, [Parameter("which", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Side, "GetTextureYOffset", ZSharpTypeInfo.Double, [Parameter("which", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Side, "GetTextureXScale", ZSharpTypeInfo.Double, [Parameter("which", ZSharpTypeInfo.Int)]);
        AddWrapperMethod(Side, "GetTextureYScale", ZSharpTypeInfo.Double, [Parameter("which", ZSharpTypeInfo.Int)]);
    }

    private static void AddSecPlaneMembers()
    {
        AddWrapperField(SecPlane, "Normal", ZSharpTypeInfo.Vector3, "Normal");
        AddWrapperField(SecPlane, "D", ZSharpTypeInfo.Double, "D");

        AddWrapperMethod(SecPlane, "isSlope", ZSharpTypeInfo.Bool, [], clrMember: "IsSlope");
        AddWrapperMethod(SecPlane, "PointOnSide", ZSharpTypeInfo.Int, [Parameter("pos", ZSharpTypeInfo.Vector3)]);
        AddWrapperMethod(SecPlane, "ZatPoint", ZSharpTypeInfo.Double, [Parameter("point", ZSharpTypeInfo.Vector2)]);
    }

    private static void AddSectorTagIteratorMembers()
    {
        AddWrapperMethod(SectorTagIterator, "Next", ZSharpTypeInfo.Int, []);
    }

    /// <summary>
    /// The <c>LevelLocals</c> members. Every one of them reads the live world, so the
    /// surface stops where the engine has a value: <c>gravity</c>, <c>aircontrol</c> and
    /// the UDMF getters are not here, because this engine has no such value to report.
    /// </summary>
    private static void AddLevelLocalsMembers()
    {
        AddWrapperField(LevelLocals, "time", ZSharpTypeInfo.Int, "Time");
        AddWrapperField(LevelLocals, "totaltime", ZSharpTypeInfo.Int, "TotalTime");
        AddWrapperField(LevelLocals, "partime", ZSharpTypeInfo.Int, "ParTime");
        AddWrapperField(LevelLocals, "levelnum", ZSharpTypeInfo.Int, "LevelNum");
        AddWrapperField(LevelLocals, "cluster", ZSharpTypeInfo.Int, "Cluster");
        AddWrapperField(LevelLocals, "sucktime", ZSharpTypeInfo.Int, "SuckTime");
        AddWrapperField(LevelLocals, "levelname", ZSharpTypeInfo.String, "LevelName");
        AddWrapperField(LevelLocals, "mapname", ZSharpTypeInfo.String, "MapName");
        AddWrapperField(LevelLocals, "airsupply", ZSharpTypeInfo.Int, "AirSupply");
        AddWrapperField(LevelLocals, "pixelstretch", ZSharpTypeInfo.Float, "PixelStretch");

        AddWrapperField(LevelLocals, "total_secrets", ZSharpTypeInfo.Int, "TotalSecrets");
        AddWrapperField(LevelLocals, "found_secrets", ZSharpTypeInfo.Int, "FoundSecrets");
        AddWrapperField(LevelLocals, "total_items", ZSharpTypeInfo.Int, "TotalItems");
        AddWrapperField(LevelLocals, "found_items", ZSharpTypeInfo.Int, "FoundItems");
        AddWrapperField(LevelLocals, "total_monsters", ZSharpTypeInfo.Int, "TotalMonsters");
        AddWrapperField(LevelLocals, "killed_monsters", ZSharpTypeInfo.Int, "KilledMonsters");

        AddWrapperField(LevelLocals, "sectors", ZSharpTypeInfo.ForArray(Sector.Type), "Sectors");
        AddWrapperField(LevelLocals, "lines", ZSharpTypeInfo.ForArray(Line.Type), "Lines");
        AddWrapperField(LevelLocals, "sides", ZSharpTypeInfo.ForArray(Side.Type), "Sides");

        AddWrapperMethod(LevelLocals, "PointInSector", Sector.Type, [Parameter("pt", ZSharpTypeInfo.Vector2)]);
        AddWrapperMethod(LevelLocals, "IsPointInLevel", ZSharpTypeInfo.Bool,
            [Parameter("point", ZSharpTypeInfo.Vector3)]);
        AddWrapperMethod(LevelLocals, "Vec2Diff", ZSharpTypeInfo.Vector2,
            [Parameter("v1", ZSharpTypeInfo.Vector2), Parameter("v2", ZSharpTypeInfo.Vector2)]);
        AddWrapperMethod(LevelLocals, "Vec3Diff", ZSharpTypeInfo.Vector3,
            [Parameter("v1", ZSharpTypeInfo.Vector3), Parameter("v2", ZSharpTypeInfo.Vector3)]);
        AddWrapperMethod(LevelLocals, "Vec2Offset", ZSharpTypeInfo.Vector2,
            [Parameter("pos", ZSharpTypeInfo.Vector2), Parameter("dir", ZSharpTypeInfo.Vector2),
             OptionalParameter("absolute", ZSharpTypeInfo.Bool, false)]);
        AddWrapperMethod(LevelLocals, "Vec3Offset", ZSharpTypeInfo.Vector3,
            [Parameter("pos", ZSharpTypeInfo.Vector3), Parameter("dir", ZSharpTypeInfo.Vector3),
             OptionalParameter("absolute", ZSharpTypeInfo.Bool, false)]);
        AddWrapperMethod(LevelLocals, "CreateSectorTagIterator", SectorTagIterator.Type,
            [Parameter("tag", ZSharpTypeInfo.Int)]);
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

        if (name.Equals("LevelLocals", StringComparison.OrdinalIgnoreCase))
            return LevelLocals.Type;

        if (name.Equals("Sector", StringComparison.OrdinalIgnoreCase))
            return Sector.Type;

        if (name.Equals("Line", StringComparison.OrdinalIgnoreCase))
            return Line.Type;

        if (name.Equals("Side", StringComparison.OrdinalIgnoreCase))
            return Side.Type;

        if (name.Equals("SecPlane", StringComparison.OrdinalIgnoreCase))
            return SecPlane.Type;

        if (name.Equals("SectorTagIterator", StringComparison.OrdinalIgnoreCase))
            return SectorTagIterator.Type;

        if (name.Equals("FLineTraceData", StringComparison.OrdinalIgnoreCase))
            return LineTraceData.Type;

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
        name.Equals("Weapon", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("LevelLocals", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Sector", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Line", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Side", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("SecPlane", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("SectorTagIterator", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("FLineTraceData", StringComparison.OrdinalIgnoreCase);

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
