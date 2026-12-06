using System;

namespace Cerulion.ZSharp.Runtime;

/// <summary>
/// One compiled script class and the generated type that implements it. Several
/// script classes can share a type when a subclass declares no members of its own.
/// </summary>
public sealed class ZSharpBehaviorInfo
{
    public readonly string ClassName;
    public readonly Type BehaviorType;

    public ZSharpBehaviorInfo(string className, Type behaviorType)
    {
        ClassName = className;
        BehaviorType = behaviorType;
    }

    public override string ToString() => $"{ClassName} -> {BehaviorType.Name}";
}
