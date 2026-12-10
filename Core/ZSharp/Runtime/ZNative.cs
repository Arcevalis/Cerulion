using Cerulion.Geometry.Vectors;
using Cerulion.Util;
using Cerulion.World;
using Cerulion.World.Entities;
using Cerulion.World.Entities.Actions;
using Cerulion.World.Entities.Definition.States;
using Cerulion.ZSharp.Runtime.Map;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// Assignment helpers for the native actor fields. Generated code calls these
/// instead of writing a property, because the target of a native write can be an
/// expression such as <c>target</c> and a property assignment on a temporary is
/// invalid C# (CS1612). Each helper returns the assigned value so an assignment
/// still works in a position that needs a value.
/// </summary>
public static class ZNative
{
    public static int Health(ZEntityRef self, int value)
    {
        self.SetHealth(value);
        return value;
    }

    public static double Angle(ZEntityRef self, double value)
    {
        self.SetAngle(value);
        return value;
    }

    public static ZVec3 Vel(ZEntityRef self, ZVec3 value)
    {
        self.SetVel(value);
        return value;
    }

    public static ZEntityRef Target(ZEntityRef self, ZEntityRef value)
    {
        self.SetTarget(value);
        return value;
    }

    public static ZEntityRef Owner(ZEntityRef self, ZEntityRef value)
    {
        self.SetOwner(value);
        return value;
    }

    /// <summary>
    /// Resizes the entity. <paramref name="testPos"/> is ZScript's third argument:
    /// when true the resize is undone if the entity no longer fits.
    /// </summary>
    public static void SetSize(ZEntityRef self, double radius, double height, bool testPos)
    {
        if (self.Resolve() is { } entity)
            ActorActions.SetSize(entity, radius, height, testPos);
    }

    public static bool GiveInventory(ZEntityRef self, string itemName, int amount) =>
        self.Resolve() is { } recipient && ActorActions.GiveInventory(recipient, itemName, amount);

    public static bool TakeInventory(ZEntityRef self, string itemName, int amount) =>
        self.Resolve() is { } recipient && ActorActions.TakeInventory(recipient, itemName, amount);

    /// <summary>
    /// Runs a vanilla action function by name. The action implementation is the
    /// same one a DECORATE frame calls, so script callers get identical behaviour.
    /// </summary>
    public static void Action(ZEntityRef self, string actionName)
    {
        if (self.Resolve() is { } entity)
            EntityActionFunctions.Find(actionName)?.Invoke(entity);
    }

    /// <summary>Runs an <c>is</c> class check against the handle's definition.</summary>
    public static bool IsA(ZEntityRef self, string className) => self.IsA(className);

    /// <summary>
    /// A class cast, the same one the reference performs: the handle when the object
    /// is of that class or a subclass of it, and the null handle otherwise.
    /// </summary>
    /// <remarks>
    /// Returning null is what makes <c>let plr = MyPlayerPawn(e.Thing); if (plr)</c>
    /// safe. A cast that kept the handle would pass the truth test and then fault the
    /// behavior on the first member access, which loses the whole class for the map.
    /// The binder drops a cast that cannot fail, so this only runs on a downcast or a
    /// cast between unrelated classes.
    /// </remarks>
    public static ZEntityRef CastAs(ZEntityRef self, string className) => self.IsA(className) ? self : default;

    /// <summary>
    /// The behavior of another entity, typed as the script class that declares the
    /// member being reached. A missing entity or a class without a behavior faults
    /// the script instead of silently using the caller's own state.
    /// </summary>
    public static T ScriptBehavior<T>(ZEntityRef entity) where T : ZBehavior
    {
        Entity? resolved = entity.Resolve();
        if (resolved == null)
            throw new ZSharpScriptException("A script member was reached through a destroyed or missing object");

        if (resolved.ScriptBehavior is not T behavior)
        {
            throw new ZSharpScriptException(
                $"Entity '{resolved.Definition.Name}' has no script behavior of type '{typeof(T).Name}'");
        }

        return behavior;
    }

    public static double Radius(ZEntityRef self, double value)
    {
        self.Radius = value;
        return value;
    }

    public static double Height(ZEntityRef self, double value)
    {
        self.Height = value;
        return value;
    }

    public static ZVec3 Scale(ZEntityRef self, ZVec3 value)
    {
        self.Scale = value;
        return value;
    }

    /// <summary>
    /// Writes one component of the entity scale. ZScript allows
    /// <c>Scale.X = v</c>, and the vector is a value type, so the component has
    /// to be written back through the mid level actor accessor. Axis 0 is the
    /// horizontal scale and axis 1 the vertical one; axis 2 has no meaning
    /// because the script scale is two dimensional.
    /// </summary>
    public static double SetScaleComponent(ZEntityRef self, int axis, double value)
    {
        ZVec3 scale = self.Scale;
        double x = scale.X;
        double y = scale.Y;
        double z = scale.Z;

        if (axis == 0)
            x = value;
        else if (axis == 1)
            y = value;
        else
            z = value;

        self.Scale = new ZVec3(x, y, z);
        return value;
    }

    public static bool Solid(ZEntityRef self, bool value)
    {
        self.Solid = value;
        return value;
    }

    public static bool Shootable(ZEntityRef self, bool value)
    {
        self.Shootable = value;
        return value;
    }

    public static bool Invisible(ZEntityRef self, bool value)
    {
        self.Invisible = value;
        return value;
    }

    public static bool Dropped(ZEntityRef self, bool value)
    {
        self.Dropped = value;
        return value;
    }

    public static bool Special(ZEntityRef self, bool value)
    {
        self.Special = value;
        return value;
    }

    public static bool IsMonster(ZEntityRef self, bool value)
    {
        self.IsMonster = value;
        return value;
    }

    /// <summary>Moves the entity, optionally dropping it onto the destination floor.</summary>
    public static void SetOrigin(ZEntityRef self, ZVec3 position, bool onGround)
    {
        if (self.Resolve() is { } entity)
            entity.SetOrigin(new Vec3D(position.X, position.Y, position.Z), onGround);
    }

    /// <summary>
    /// Spawns a class at a position and returns a handle to it. The spawn flags
    /// are accepted for compatibility; this engine has no replacement pass at run
    /// time because replacements are resolved when definitions are composed.
    /// </summary>
    public static ZEntityRef Spawn(ZEntityRef self, string className, ZVec3 position, int flags)
    {
        Entity? spawned = WorldStatic.EntityManager.Create(className, new Vec3D(position.X, position.Y, position.Z));
        return ZEntityRef.From(spawned);
    }

    public static void Destroy(ZEntityRef self)
    {
        if (self.Resolve() is { } entity)
            entity.World.EntityManager.Destroy(entity);
    }

    /// <summary>
    /// The reference's <c>Actor.LineTrace</c>: casts a ray from the actor and fills
    /// <paramref name="data"/> with what it hit, which may be null when the caller only wants
    /// the answer. The angle and pitch are degrees and the pitch is positive when the ray
    /// points down, exactly as the reference declares them, so both are converted here.
    /// </summary>
    public static bool LineTrace(ZEntityRef self, double angle, double distance, double pitch, int flags,
        double offsetZ, double offsetForward, double offsetSide, ZLineTraceData? data)
    {
        if (self.Resolve() is not { } entity)
        {
            data?.Data.Reset();
            return false;
        }

        return WorldStatic.World.TraceLine(entity, MathHelper.ToRadians(angle), distance,
            -MathHelper.ToRadians(pitch), (LineTraceOptions)flags, offsetZ, offsetForward, offsetSide, data?.Data);
    }

    /// <summary>Formats and prints a line to the console through the world.</summary>
    public static void Printf(string format, object[] arguments)
    {
        string message = ZFormat.Sprintf(format, arguments);
        (string text, Graphics.Color? color) = Util.Consoles.ConsoleText.DecodeColors(message);
        WorldStatic.World.PrintMessage(text, color);
    }

    public static int CVarInt(string name) => CVar(name)?.AsInt ?? 0;

    public static double CVarDouble(string name) => CVar(name)?.AsDouble ?? 0;

    public static bool CVarBool(string name) => CVar(name)?.AsBool ?? false;

    public static string CVarString(string name) => CVar(name)?.AsString ?? string.Empty;

    public static int CVarSetInt(string name, int value)
    {
        CVar(name)?.SetInt(value);
        return value;
    }

    public static double CVarSetDouble(string name, double value)
    {
        CVar(name)?.SetDouble(value);
        return value;
    }

    public static bool CVarSetBool(string name, bool value)
    {
        CVar(name)?.SetBool(value);
        return value;
    }

    public static string CVarSetString(string name, string value)
    {
        CVar(name)?.SetString(value);
        return value;
    }

    private static Resources.Definitions.CVarInfo.CVar? CVar(string name) =>
        WorldStatic.World.ArchiveCollection.CVars.Get(name);
}
