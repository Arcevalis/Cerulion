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
}
