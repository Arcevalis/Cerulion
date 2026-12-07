using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// One compiled script <c>BaseStatusBar</c> and the generated type the world
/// instantiates for it.
/// </summary>
/// <remarks>
/// <see cref="HasCustomDraw"/> and <see cref="HasCustomCrosshair"/> are decided at
/// compile time by walking the class's script ancestors: a class that inherits
/// <c>Draw</c> from a script base still owns the bar, because the generated class
/// inherits the generated override along with it.
/// </remarks>
public sealed class ZSharpStatusBarInfo
{
    public readonly string ClassName;
    public readonly Type BarType;

    /// <summary>How many base classes the script class has, so "most derived" can be resolved.</summary>
    public readonly int Depth;

    /// <summary>True when the class overrides <c>Draw</c> and therefore owns the bar.</summary>
    public readonly bool HasCustomDraw;

    /// <summary>True when the class overrides <c>DrawCrosshair</c>, which replaces the engine's.</summary>
    public readonly bool HasCustomCrosshair;

    public ZSharpStatusBarInfo(string className, Type barType, int depth, bool hasCustomDraw,
        bool hasCustomCrosshair)
    {
        ClassName = className;
        BarType = barType;
        Depth = depth;
        HasCustomDraw = hasCustomDraw;
        HasCustomCrosshair = hasCustomCrosshair;
    }

    public override string ToString() => $"{ClassName} -> {BarType.Name}";
}
