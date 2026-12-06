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
    public static ZSharpClassInfo Actor { get; }

    /// <summary>The type of <c>self</c> inside a script class.</summary>
    public static ZSharpTypeInfo ActorType => Actor.Type;

    static ZSharpNativeClasses()
    {
        Object = new ZSharpClassInfo("Object", ZSharpSpan.None, null, isNative: true, classIndex: 0);
        Actor = new ZSharpClassInfo("Actor", ZSharpSpan.None, Object, isNative: true, classIndex: 1);

        AddField("health", ZSharpTypeInfo.Int, ZSharpNativeField.Health);
        AddField("pos", ZSharpTypeInfo.Vector3, ZSharpNativeField.Position, readOnly: true);
        AddField("angle", ZSharpTypeInfo.Double, ZSharpNativeField.Angle);
        AddField("vel", ZSharpTypeInfo.Vector3, ZSharpNativeField.Velocity);
        AddField("target", Actor.Type, ZSharpNativeField.Target);
        AddField("owner", Actor.Type, ZSharpNativeField.Owner);

        AddMethod("Tick", ZSharpTypeInfo.Void, ZSharpNativeMethod.Tick, isVirtual: true);
        AddMethod("PostBeginPlay", ZSharpTypeInfo.Void, ZSharpNativeMethod.PostBeginPlay, isVirtual: true);
        AddMethod("Initialize", ZSharpTypeInfo.Void, ZSharpNativeMethod.Initialize, isVirtual: true);
        AddMethod("IsDead", ZSharpTypeInfo.Bool, ZSharpNativeMethod.IsDead, isVirtual: false);

        List<ZSharpParameterInfo> logParameters = [new("message", ZSharpTypeInfo.String, ZSharpSpan.None)];
        Actor.TryAddMethod(new ZSharpMethodInfo("A_Log", Actor, ZSharpTypeInfo.Void, logParameters, isStatic: false,
            isVirtual: false, isOverride: false, isFinal: false, isPrivate: false, isProtected: false, body: null,
            slot: -1, ZSharpNativeMethod.ALog, ZSharpSpan.None));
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

        if (name.Equals("Actor", StringComparison.OrdinalIgnoreCase))
            return Actor.Type;

        return null;
    }

    /// <summary>True for the class names that are always available to a script.</summary>
    public static bool IsNativeClassName(string name) =>
        name.Equals("Object", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Actor", StringComparison.OrdinalIgnoreCase);
}
