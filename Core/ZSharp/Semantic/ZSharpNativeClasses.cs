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
        ["vector3"] = ZSharpTypeInfo.Vector3
    };

    public static ZSharpClassInfo Object { get; }
    public static ZSharpClassInfo Thinker { get; }
    public static ZSharpClassInfo Actor { get; }
    public static ZSharpClassInfo ThinkerIterator { get; }
    public static ZSharpClassInfo EventHandler { get; }
    public static ZSharpClassInfo WorldEvent { get; }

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
        WorldEvent = new ZSharpClassInfo("WorldEvent", ZSharpSpan.None, Object, isNative: true, classIndex: 5,
            clrName: "ZWorldEvent");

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

        WorldEvent.TryAddField(new ZSharpFieldInfo("thing", WorldEvent, Actor.Type, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.WorldEventThing, ZSharpSpan.None));

        WorldEvent.TryAddField(new ZSharpFieldInfo("issavegame", WorldEvent, ZSharpTypeInfo.Bool, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.WorldEventIsSaveGame, ZSharpSpan.None));

        WorldEvent.TryAddField(new ZSharpFieldInfo("isreopen", WorldEvent, ZSharpTypeInfo.Bool, isStatic: false,
            isReadOnly: true, isPrivate: false, isProtected: false, initializer: null, slot: -1,
            ZSharpNativeField.WorldEventIsReopen, ZSharpSpan.None));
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

        return null;
    }

    /// <summary>True for the class names that are always available to a script.</summary>
    public static bool IsNativeClassName(string name) =>
        name.Equals("Object", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Thinker", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Actor", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("ThinkerIterator", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("EventHandler", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("WorldEvent", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when <paramref name="info"/> is a world event handler rather than an
    /// actor: it derives from <c>EventHandler</c> and has no actor definition.
    /// </summary>
    public static bool IsEventHandlerClass(ZSharpClassInfo info)
    {
        ZSharpClassInfo? current = info;
        int guard = 0;

        while (current != null && guard++ < 256)
        {
            if (ReferenceEquals(current, EventHandler))
                return true;

            current = current.BaseClass;
        }

        return false;
    }

    /// <summary>True when a declared parent name means "world event handler".</summary>
    public static bool IsEventHandlerParent(string? parent) =>
        parent != null && parent.Equals("EventHandler", StringComparison.OrdinalIgnoreCase);
}
