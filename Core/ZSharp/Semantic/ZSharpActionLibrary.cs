using Cerulion.ZSharp.Ast;

namespace Cerulion.ZSharp.Semantic;

/// <summary>
/// The action functions a script may call. Every entry is backed by a typed
/// implementation in <see cref="Cerulion.World.Entities.Actions.ActorActions"/>,
/// so this table is also the list of actions that actually work. A name that is
/// only a stub in the DECORATE registry is deliberately absent here: a script
/// calling it gets a type error instead of silently doing nothing.
/// </summary>
public static class ZSharpActionLibrary
{
    public static void AddTo(ZSharpClassInfo actor)
    {
        Add(actor, "A_SetSize", ZSharpNativeMethod.SetSize, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("radius", ZSharpTypeInfo.Double, ZSharpSpan.None),
            new ZSharpParameterInfo("height", ZSharpTypeInfo.Double, ZSharpSpan.None),
            new ZSharpParameterInfo("testpos", ZSharpTypeInfo.Bool, ZSharpSpan.None,
                ZSharpConstantValue.FromBoolean(false)));

        Add(actor, "A_GiveInventory", ZSharpNativeMethod.GiveInventory, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("item", ZSharpTypeInfo.Name, ZSharpSpan.None),
            new ZSharpParameterInfo("amount", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(1)));

        Add(actor, "A_TakeInventory", ZSharpNativeMethod.TakeInventory, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("item", ZSharpTypeInfo.Name, ZSharpSpan.None),
            new ZSharpParameterInfo("amount", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(1)));

        Add(actor, "SetOrigin", ZSharpNativeMethod.SetOrigin, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("position", ZSharpTypeInfo.Vector3, ZSharpSpan.None),
            new ZSharpParameterInfo("onGround", ZSharpTypeInfo.Bool, ZSharpSpan.None,
                ZSharpConstantValue.FromBoolean(true)));

        Add(actor, "Spawn", ZSharpNativeMethod.Spawn, actor.Type,
            new ZSharpParameterInfo("className", ZSharpTypeInfo.String, ZSharpSpan.None),
            new ZSharpParameterInfo("position", ZSharpTypeInfo.Vector3, ZSharpSpan.None),
            new ZSharpParameterInfo("flags", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)));

        Add(actor, "Destroy", ZSharpNativeMethod.Destroy, ZSharpTypeInfo.Void);

        // Vanilla actions that take no arguments are forwarded to the same
        // implementation the DECORATE dispatcher calls. Actions that read frame
        // arguments are deliberately absent: a script call has no frame args, and
        // pretending otherwise would run them with silently wrong numbers.
        AddAction(actor, "A_Look", "A_LOOK");
        AddAction(actor, "A_Chase", "A_CHASE");
        AddAction(actor, "A_ClosetLook", "A_CLOSETLOOK");
        AddAction(actor, "A_ClosetChase", "A_CLOSETCHASE");
        AddAction(actor, "A_FaceTarget", "A_FACETARGET");
        AddAction(actor, "A_Tracer", "A_TRACER");
        AddAction(actor, "A_SargAttack", "A_SARGATTACK");
        AddAction(actor, "A_TroopAttack", "A_TROOPATTACK");
        AddAction(actor, "A_SkelMissile", "A_SKELMISSILE");
        AddAction(actor, "A_SkullAttack", "A_SKULLATTACK");
        AddAction(actor, "A_VileChase", "A_VILECHASE");
        AddAction(actor, "A_HealChase", "A_HEALCHASE");
        AddAction(actor, "A_SeekTracer", "A_SEEKTRACER");
        AddAction(actor, "A_SpawnFly", "A_SPAWNFLY");
        AddAction(actor, "A_KeenDie", "A_KEENDIE");
        AddAction(actor, "A_LineEffect", "A_LINEEFFECT");
        AddAction(actor, "A_WeaponReady", "A_WEAPONREADY");
    }

    private static void Add(ZSharpClassInfo actor, string name, ZSharpNativeMethod native,
        ZSharpTypeInfo returnType, params ZSharpParameterInfo[] parameters)
    {
        actor.TryAddMethod(new ZSharpMethodInfo(name, actor, returnType, parameters, isStatic: false,
            isVirtual: false, isOverride: false, isFinal: false, isPrivate: false, isProtected: false, body: null,
            slot: -1, native, ZSharpSpan.None));
    }

    private static void AddAction(ZSharpClassInfo actor, string name, string nativeAction)
    {
        actor.TryAddMethod(new ZSharpMethodInfo(name, actor, ZSharpTypeInfo.Void, [], isStatic: false,
            isVirtual: false, isOverride: false, isFinal: false, isPrivate: false, isProtected: false, body: null,
            slot: -1, ZSharpNativeMethod.None, ZSharpSpan.None, nativeAction));
    }
}
