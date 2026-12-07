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

        // Psprites. A layer is identified by id: 1 is the weapon, 1000 its flash, and
        // anything else is an overlay the mod owns. The reference's `statelabel`
        // parameter is a string here, with the same `"Label+2"` offset syntax.
        Add(actor, "A_Overlay", ZSharpNativeMethod.Overlay, ZSharpTypeInfo.Bool,
            new ZSharpParameterInfo("layer", ZSharpTypeInfo.Int, ZSharpSpan.None),
            new ZSharpParameterInfo("start", ZSharpTypeInfo.String, ZSharpSpan.None,
                ZSharpConstantValue.FromString(string.Empty)),
            new ZSharpParameterInfo("nooverride", ZSharpTypeInfo.Bool, ZSharpSpan.None,
                ZSharpConstantValue.FromBoolean(false)));

        Add(actor, "A_OverlayOffset", ZSharpNativeMethod.OverlayOffset, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("layer", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(1)),
            new ZSharpParameterInfo("wx", ZSharpTypeInfo.Double, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)),
            new ZSharpParameterInfo("wy", ZSharpTypeInfo.Double, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(32)),
            new ZSharpParameterInfo("flags", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)));

        Add(actor, "A_WeaponOffset", ZSharpNativeMethod.WeaponOffset, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("wx", ZSharpTypeInfo.Double, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)),
            new ZSharpParameterInfo("wy", ZSharpTypeInfo.Double, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(32)),
            new ZSharpParameterInfo("flags", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)));

        Add(actor, "A_OverlayAlpha", ZSharpNativeMethod.OverlayAlpha, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("layer", ZSharpTypeInfo.Int, ZSharpSpan.None),
            new ZSharpParameterInfo("alph", ZSharpTypeInfo.Double, ZSharpSpan.None));

        Add(actor, "A_OverlayScale", ZSharpNativeMethod.OverlayScale, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("layer", ZSharpTypeInfo.Int, ZSharpSpan.None),
            new ZSharpParameterInfo("wx", ZSharpTypeInfo.Double, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(1)),
            new ZSharpParameterInfo("wy", ZSharpTypeInfo.Double, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)),
            new ZSharpParameterInfo("flags", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)));

        Add(actor, "A_OverlayFlags", ZSharpNativeMethod.OverlayFlags, ZSharpTypeInfo.Void,
            new ZSharpParameterInfo("layer", ZSharpTypeInfo.Int, ZSharpSpan.None),
            new ZSharpParameterInfo("flags", ZSharpTypeInfo.Int, ZSharpSpan.None),
            new ZSharpParameterInfo("set", ZSharpTypeInfo.Bool, ZSharpSpan.None));

        Add(actor, "A_ClearOverlays", ZSharpNativeMethod.ClearOverlays, ZSharpTypeInfo.Int,
            new ZSharpParameterInfo("start", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)),
            new ZSharpParameterInfo("stop", ZSharpTypeInfo.Int, ZSharpSpan.None,
                ZSharpConstantValue.FromInteger(0)),
            new ZSharpParameterInfo("safety", ZSharpTypeInfo.Bool, ZSharpSpan.None,
                ZSharpConstantValue.FromBoolean(true)));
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
